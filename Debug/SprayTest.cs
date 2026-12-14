#if DEBUG
using Il2CppScheduleOne.Graffiti;
using Il2CppScheduleOne.NPCs.Behaviour;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.DevUtilities;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

public sealed partial class Mod
{
    WorldSpraySurface testSpray;
    float wipeUntil;

    // dripspray: paint the nearest world surface and say where to stand. dripspray wipe: hold the sponge down.
    // dripspray mark: leave a Drip dab where the camera points. dripspray state: log what is left.
    void SprayCommand(string step)
    {
        var camera = PlayerSingleton<PlayerCamera>.Instance.Camera.transform;
        if (step == "wipe") { wipeUntil = Time.time + 2.5f; return; }
        if (step == "mark")
        {
            if (!Targets.Aim(new Ray(camera.position, camera.forward), out var hit)) { MelonLogger.Warning("[Debug] dripspray mark: no surface in reach"); return; }
            paint.Dab(hit, .09f, Color.cyan);
            paint.End();
            MelonLogger.Msg($"[Debug] dripspray mark: {paint.Count} Drip strokes");
            return;
        }
        if (step == "state")
        {
            MelonLogger.Msg($"[Debug] dripspray state: game pixels {(testSpray == null ? -1 : testSpray.DrawingPaintedPixelCount)}, Drip strokes {paint?.Count}");
            return;
        }
        testSpray = Object.FindObjectsOfType<WorldSpraySurface>()
            .Where(s => s.DrawingPaintedPixelCount == 0)
            .OrderBy(s => (s.CenterPoint - camera.position).sqrMagnitude).FirstOrDefault();
        var painter = Resources.FindObjectsOfTypeAll<GraffitiBehaviour>().FirstOrDefault(b => b._drawinglist != null && b._drawinglist.Count > 0);
        if (testSpray == null || painter == null) { MelonLogger.Warning($"[Debug] dripspray: surface {testSpray != null}, drawing {painter != null}"); return; }
        for (int i = 0; i < painter._drawinglist.Count; i++)
        {
            var drawing = painter._drawinglist[i];
            if (!testSpray.WillDrawingFit(drawing.Width, drawing.Height)) continue;
            testSpray.LoadSerializedDrawing(drawing, true);
            break;
        }
        var c = testSpray.CenterPoint;
        var f = testSpray.BottomLeftPoint.forward;
        MelonLogger.Msg($"[Debug] dripspray: {testSpray.name} centre {c.x:F2} {c.y:F2} {c.z:F2} forward {f.x:F2} {f.y:F2} {f.z:F2}");
    }
}
#endif
