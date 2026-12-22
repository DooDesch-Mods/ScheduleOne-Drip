using DooDesch.Localization;
using DooDesch.Requirements;
using MelonLoader;
using UnityEngine;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using GameInput = Il2CppScheduleOne.GameInput;

[assembly: MelonInfo(typeof(Drip.Mod), "Drip", DooDesch.ModVersion.Current, "DooDesch", "https://github.com/DooDesch-Mods/ScheduleOne-Drip")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace Drip;

public sealed partial class Mod : MelonMod
{
    bool main, registered, failed, held, spongeHeld;
    bool waitForRelease;
    Paint paint;
    readonly System.Random random = new();

    public override void OnInitializeMelon()
    {
        Require.Check();
        // The prompt panel keeps its labels until it is rebuilt.
        L10n.Changed += () => Hints(0);
        S1API.Lifecycle.GameLifecycle.OnSaveStart += SavePaint;
    }

    public override void OnSceneWasLoaded(int index, string name)
    {
        if (name == "Main") main = true;
    }

    public override void OnSceneWasUnloaded(int index, string name)
    {
        if (name != "Main") return;
        main = registered = held = failed = spraying = false;
        listed = false;
        Hints(0);
        hintFailed = false;
        goods.Clear();
#if DEBUG
        hardware = null;
#endif
        nextShop = 0;
        runs.Clear();
        wetPaint.Clear();
        spongeHeld = false;
        wiping = false;
        sprays = null;
        cleaned.Clear();
        StopSprayScrub();
        ClosePicker();
        ReleaseCan();
        var old = paint;
        paint = null;
        old?.Dispose();
        Surfaces.Reset();
    }

    public override void OnApplicationQuit() => paint?.Dispose();

    void SavePaint()
    {
        try { paint?.Save(); }
        catch (Exception ex) { LoggerInstance.Error("Drip paint was not saved: " + ex); }
    }

    public override void OnUpdate()
    {
        if (!main || failed) return;
#if DEBUG
        var clock = System.Diagnostics.Stopwatch.StartNew();
#endif
        try { Tick(); }
        catch (Exception ex)
        {
            failed = true;
            held = false;
            Hints(0);
            LoggerInstance.Error("Drip stopped in this scene: " + ex);
            ClosePicker();
            ReleaseCan();
        }
#if DEBUG
        if (checking != null) ticks.Add((float)clock.Elapsed.TotalSeconds);
#endif
    }

    void TakeBack(bool forward)
    {
        runs.Clear();
        wetPaint.Clear();
        Stop();
        paint.Undo(forward);
    }

    void Tick()
    {
        if (!registered) RegisterItems();
        if (!Singleton<LoadManager>.InstanceExists) return;
        var load = Singleton<LoadManager>.Instance;
        if (!load.IsGameLoaded || !PlayerSingleton<PlayerInventory>.InstanceExists ||
            !PlayerSingleton<PlayerCamera>.InstanceExists) return;
        var inv = PlayerSingleton<PlayerInventory>.Instance;
        if (!listed && Time.unscaledTime >= nextShop) ListInShops();
#if DEBUG
        ShopProbe(inv, load.TimeSinceGameLoaded);
#endif
        var pc = PlayerSingleton<PlayerCamera>.Instance;
        var camera = pc.Camera;
        if (camera == null || !NativeBus.IsConnected || string.IsNullOrEmpty(NativeBus.LocalPlayerId)) return;
        if (NativeBus.IsHost && string.IsNullOrEmpty(load.LoadedGameFolderPath)) return;
        string folder = NativeBus.IsHost ? Path.Combine(load.LoadedGameFolderPath, "Modded", "Drip") : null;
#if DEBUG
        DebugFolder(ref folder);
#endif
        Surfaces.Tick(camera.transform.position, held);
        paint ??= new Paint(folder);
        paint.Sync();
        paint.Follow(camera);
        float dt = Mathf.Min(.06f, Time.deltaTime);
        Flow(dt);
        suds?.Update(camera.transform, dt);
        paint.Flush();
#if DEBUG
        if (DebugDrive(load, inv, camera, folder)) return;
#endif
        bool focus = Application.isFocused;
        bool palette = Input.GetMouseButton(1);
        bool primary = Input.GetMouseButton(0);
        var aim = camera.transform;
        var ray = new Ray(aim.position, aim.forward);
#if DEBUG
        bool request = false;
        DebugInput(load, pc, camera, inv, ref focus, ref request, ref palette, ref primary, ref ray);
#endif
        bool enabled = !GameInput.IsTyping && pc.activeUIElements.Count == 0 && dt > 0 &&
                       inv.EquippingEnabled && (pc.CanLook || picker != null || dragCamera != null) && focus;
#if DEBUG
        DebugWash(folder, ref enabled, ref palette, ref primary, ref ray);
        if (enabled && request) Give(inv);
#endif
        var tool = enabled ? inv.EquippedItem?.Definition?.ID : null;
        if (spongeHeld != (tool == SpongeId))
        {
            ReleaseDrag();
            reach = glide = compression = pressSpeed = 0;
            lastSurface = null;
            Stop();
            ClosePicker();
            spongeHeld = tool == SpongeId;
        }
        held = spongeHeld || tool == CanId;
        Hints(!held ? 0 : spongeHeld ? 2 : palette ? 3 : 1);
        if (spongeHeld) palette = false;
        if (sponge != null && !spongeHeld) sponge.SetActive(false);
        if (can != null && spongeHeld) can.SetActive(false);
        if (!held)
        {
            ClosePicker();
            Stop();
            if (can != null) can.SetActive(false);
            UpdateMist(aim, dt);
            return;
        }
        if (palette && picker == null)
        {
            picker = pc;
            recent = paint.Recent();
            pc.SetCanLook(false);
            pc.FreeMouse();
        }
        if (!palette) ClosePicker();
        if (Input.GetKeyDown(KeyCode.Z))
        {
            TakeBack(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            waitForRelease = true;
        }
        if (palette) waitForRelease = true;
        if (!primary) waitForRelease = false;
        bool down = !waitForRelease && !palette && primary;
        bool hit = spongeHeld ? DragAim(pc, camera, ray, down, dt, out var h) : Targets.Aim(ray, out h);
        preview = hit ? camera.pixelHeight * (spongeHeld ? Paint.WipeRadius : Radius(h.Distance)) /
            (2 * h.Distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f)) : 0;
        if (spongeHeld)
        {
            if (down && hit)
            {
                Wipe(h);
                ScrubSpray(h, dt);
            }
            else
            {
                if (down) Pause(); else Stop();
                StopSprayScrub();
            }
            UpdateSponge(aim, down && hit, h, dt);
        }
        else
        {
            if (down && hit) Spray(h, dt);
            else if (down) Miss(ray, dt);
            else Stop();
            UpdateCan(aim, down, dt);
        }
        UpdateMist(aim, dt);
        paint.Flush();
    }
}
