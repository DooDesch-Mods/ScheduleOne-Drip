#if DEBUG
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace Drip;

// dripbench [wipe|idle] [seconds]: hold the sponge on the surface in front of the camera (wipe) or hold it
// without touching (idle) and log the frame times. Both first paint a block of Drip graffiti to scrub.
public sealed partial class Mod
{
    string benchMode;
    int benchPhase, benchBase = -1, benchLayers = 1, benchPigment;
    float benchStart, benchEnd, benchSeconds;
    bool benchActive;
    Vector2 benchPointer, benchDelta;
    readonly List<float> benchFrames = new();

    void BenchCommand(string[] parts)
    {
        string mode = parts.Length > 1 ? parts[1].ToLowerInvariant() : "wipe";
        float seconds = parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 8;
        if (mode != "wipe" && mode != "idle")
        {
            MelonLogger.Warning("[Debug] dripbench: mode must be wipe or idle");
            return;
        }
        benchLayers = parts.Length > 3 && int.TryParse(parts[3], out var l) ? Mathf.Clamp(l, 1, 200) : 1;
        benchMode = mode;
        benchSeconds = seconds;
        benchPhase = 0;
        MelonLogger.Msg($"[Bench] {mode} for {seconds:F0}s over {benchLayers} layers requested");
    }

    void BenchTick(PlayerInventory inv, Camera camera, ref bool focus, ref bool primary, ref bool palette)
    {
        if (benchMode == null) return;
        focus = true;
        palette = false;
        if (benchPhase == 0)
        {
            Give(inv, SpongeId);
            benchPhase = 1;
            benchStart = Time.time;
            return;
        }
        if (benchPhase == 1)
        {
            if (!spongeHeld) { primary = false; return; }
            // Both modes face the same fresh graffiti, so the difference is the sponge's own work.
            if (benchBase < 0) benchBase = paint.Count;
            while (paint.Count > benchBase) { int count = paint.Count; paint.Undo(false); if (paint.Count == count) break; }
            BenchPaint(camera);
            benchPigment = paint.Pigment;
            benchFrames.Clear();
            benchPointer = Vector2.zero;
            benchStart = Time.time;
            benchEnd = benchStart + benchSeconds;
            benchPhase = 2;
            benchActive = benchMode == "wipe";
            return;
        }
        float age = Time.time - benchStart;
        if (Time.time >= benchEnd)
        {
            BenchReport();
            benchMode = null;
            benchActive = false;
            primary = false;
            return;
        }
        // The warm-up second lets the first wet film batches exist before frames are counted.
        if (age > 1) benchFrames.Add(Time.unscaledDeltaTime);
        if (benchMode != "wipe") { primary = false; return; }
        primary = true;
        var aim = new Vector2(.3f * Mathf.Sin(age * 2.9f), .1f * Mathf.Sin(age * 1.6f));
        benchDelta = (aim - benchPointer) * Mathf.Rad2Deg;
        benchPointer = aim;
    }

    void BenchPaint(Camera camera)
    {
        var t = camera.transform;
        int dabs = 0;
        // Every layer is its own stroke over the same spot, like spraying one place again and again.
        for (int layer = 0; layer < benchLayers; layer++)
        {
            for (float y = -.12f; y <= .121f; y += .06f)
                for (float x = -.3f; x <= .301f; x += .06f)
                {
                    var ray = new Ray(t.position, t.TransformDirection(new Vector3(x, y, 1).normalized));
                    if (!Targets.Aim(ray, out var h)) continue;
                    paint.Dab(h, .112f, Color.HSVToRGB((dabs * .13f) % 1, .9f, 1));
                    dabs++;
                }
            paint.End();
        }
        paint.Flush();
        MelonLogger.Msg($"[Bench] painted {dabs} dabs in {benchLayers} layers");
    }

    // Wiping removes paint, undo brings all of it back, redo removes the same paint again.
    void BenchCheckUndo()
    {
        if (benchMode != "wipe") return;
        paint.End();
        int wiped = paint.Pigment;
        bool counted = paint.LiveCounted;
        paint.Undo(false);
        paint.Flush();
        int restored = paint.Pigment;
        bool countedAfterUndo = paint.LiveCounted;
        paint.Undo(true);
        paint.Flush();
        int again = paint.Pigment;
        bool ok = wiped < benchPigment && restored == benchPigment && again == wiped && counted && countedAfterUndo && paint.LiveCounted;
        MelonLogger.Msg($"[Bench] {(ok ? "PASS" : "FAIL")} undo/redo pigment painted={benchPigment} wiped={wiped} undone={restored} redone={again} liveCounts={counted}/{countedAfterUndo}/{paint.LiveCounted}");
    }

    void BenchReport()
    {
        if (benchFrames.Count == 0) { MelonLogger.Warning("[Bench] no frames recorded"); return; }
        var sorted = new List<float>(benchFrames);
        sorted.Sort();
        float sum = 0;
        foreach (var f in sorted) sum += f;
        float avg = sum / sorted.Count;
        float p95 = sorted[(int)(sorted.Count * .95f)];
        var text = $"[Bench] {benchMode} frames={sorted.Count} avg={avg * 1000:F1}ms ({1 / avg:F1} fps) " +
                   $"p95={p95 * 1000:F1}ms max={sorted[^1] * 1000:F1}ms strokes={paint?.Count} waterspots={paint?.WaterCount}";
        MelonLogger.Msg(text);
        BenchCheckUndo();
        MelonLogger.Msg("[Bench] done");
    }
}
#endif
