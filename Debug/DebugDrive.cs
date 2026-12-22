#if DEBUG
using HarmonyLib;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace Drip;

// The hooks Tick calls for the scripted probes, selected by the DRIP_PROBE environment variable.
public sealed partial class Mod
{
    static string ProbeMode => Environment.GetEnvironmentVariable("DRIP_PROBE");

    void DebugFolder(ref string folder)
    {
        if (ProbeMode is "wash" or "film" or "gesture")
            folder = Path.Combine(folder, "Wash" + Environment.ProcessId);
    }

    // True when a probe takes over the frame.
    bool DebugDrive(LoadManager load, PlayerInventory inv, Camera camera, string folder)
    {
        if (ProbeMode == "film")
        {
            FilmProbe(camera);
            return true;
        }
        if (ProbeMode == "wash" && load.TimeSinceGameLoaded > 5 && !surveyed)
            Survey(camera);
        if (ProbeMode == "duo")
        {
            DuoProbe(load.TimeSinceGameLoaded);
            paint.Flush();
            return true;
        }
        return Probe(inv, camera, load, folder);
    }

    void DebugInput(LoadManager load, PlayerCamera pc, Camera camera, PlayerInventory inv,
        ref bool focus, ref bool request, ref bool palette, ref bool primary, ref Ray ray)
    {
        if (shopStep == 3) focus = true;
        if (Time.time < wipeUntil) { focus = true; primary = true; palette = false; }
        TestControls(load, pc, ref focus, ref request, ref palette, ref primary, ref ray);
        BenchTick(inv, camera, ref focus, ref primary, ref palette);
        CheckInput(camera, ref focus, ref palette, ref primary, ref ray);
        if (gestureTest && load.TimeSinceGameLoaded > 4)
        {
            focus = true;
            primary = GestureProbe(camera, pc, inv);
            palette = false;
        }
    }

    void DebugWash(string folder, ref bool enabled, ref bool palette, ref bool primary, ref Ray ray)
    {
        if (shopStep != 3 || ProbeMode != "wash") return;
        enabled = true;
        WashProbe(folder, ref primary, ref ray);
        palette = washStep == 4 && Time.time - washStart < 12;
    }

    static int lastCommandFrame = -1;
    static string lastCommand;

    internal static bool TryCommand(string line)
    {
        var parts = (line ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        string name = parts[0].ToLowerInvariant();
        if (name != "driphelp" && name != "dripgive" && name != "dripspray" && name != "dripbench" && name != "dripcheck") return false;
        // One console entry reaches both SubmitCommand overloads.
        if (lastCommandFrame == Time.frameCount && lastCommand == line.Trim()) return true;
        lastCommandFrame = Time.frameCount;
        lastCommand = line.Trim();
        if (name == "driphelp")
        {
            MelonLogger.Msg("[Debug] driphelp - this list. dripgive [sponge] - put the can or the sponge in your inventory. dripspray [wipe|mark|state] - test a game spray. dripbench [wipe|idle] [seconds] - log frame times while sponging. dripcheck [name] - scripted checks of spraying, undo, pieces and saving.");
            return true;
        }
        var mod = Melon<Mod>.Instance;
        if (!mod.registered || !PlayerSingleton<PlayerInventory>.InstanceExists)
        {
            MelonLogger.Warning("[Debug] dripgive: load a save first.");
            return true;
        }
        if (name == "dripbench")
        {
            mod.BenchCommand(parts);
            return true;
        }
        if (name == "dripcheck")
        {
            if (mod.paint == null) MelonLogger.Warning("[Check] FAIL no canvas yet");
            else mod.CheckCommand(parts);
            return true;
        }
        if (name == "dripspray")
        {
            mod.SprayCommand(parts.Length > 1 ? parts[1].ToLowerInvariant() : "");
            return true;
        }
        string id = parts.Length > 1 && parts[1].Equals("sponge", StringComparison.OrdinalIgnoreCase) ? SpongeId : CanId;
        mod.Give(PlayerSingleton<PlayerInventory>.Instance, id);
        MelonLogger.Msg("[Debug] dripgive: holding " + PlayerSingleton<PlayerInventory>.Instance.EquippedItem?.Definition?.ID);
        return true;
    }
}

[HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(string) })]
static class ConsoleStringPatch
{
    static bool Prefix(string args)
    {
        try { return !Mod.TryCommand(args); }
        catch (Exception e) { MelonLogger.Error("[Debug] console command failed: " + e); return true; }
    }
}

[HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(Il2CppSystem.Collections.Generic.List<string>) })]
static class ConsoleListPatch
{
    static bool Prefix(Il2CppSystem.Collections.Generic.List<string> args)
    {
        try
        {
            if (args == null) return true;
            var parts = new string[args.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = args[i];
            return !Mod.TryCommand(string.Join(" ", parts));
        }
        catch (Exception e) { MelonLogger.Error("[Debug] console command failed: " + e); return true; }
    }
}
#endif
