using Il2CppScheduleOne.Graffiti;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

public sealed partial class Mod
{
    // Metres per drawing pixel, as SpraySurface.ToWorldPosition uses it.
    const float SprayPixel = .006666671f;
    const float SprayScrubSeconds = 1;
    SpraySurface[] sprays;
    SpraySurface scrubbed;
    bool spraysStale = true;
    float scrubTime;
    readonly Dictionary<int, float> cleaned = new();

    // S1API's SpraySurface cannot clean a drawing and leaves out vehicle surfaces, so this calls the game.
    void ScrubSpray(RaycastHit h, float dt)
    {
        // Vehicles with a surface can spawn at any time, so the list is read again once per stroke of the sponge.
        // A scene-wide search every frame cost most of the frame time while scrubbing a plain wall.
        if (sprays == null || spraysStale)
        {
            sprays = Object.FindObjectsOfType<SpraySurface>();
            spraysStale = false;
        }
        var spray = SprayAt(h.point);
        if (spray != scrubbed)
        {
            scrubbed = spray;
            scrubTime = 0;
        }
        if (spray == null) return;
        scrubTime += dt;
        if (scrubTime < SprayScrubSeconds) return;
        scrubTime = 0;
        cleaned[spray.GetInstanceID()] = Time.time + 3;
        // The same call as the game's own cleaning, so cartel graffiti pays out as usual and co-op follows.
        spray.CleanGraffiti();
        LoggerInstance.Msg("Scrubbed off a game spray");
    }

    SpraySurface SprayAt(Vector3 point)
    {
        foreach (var spray in sprays)
        {
            if (spray == null || spray.BottomLeftPoint == null || spray.CurrentEditor != null ||
                spray.DrawingPaintedPixelCount <= 0) continue;
            // The clean arrives over the network, so a second call in between would pay the reward twice.
            if (cleaned.TryGetValue(spray.GetInstanceID(), out var until) && Time.time < until) continue;
            var local = spray.BottomLeftPoint.InverseTransformPoint(point);
            if (local.x <= .02f && local.x >= -spray.Width * SprayPixel - .02f && local.y >= -.02f &&
                local.y <= spray.Height * SprayPixel + .02f && Mathf.Abs(local.z) < .2f) return spray;
        }
        return null;
    }

    void StopSprayScrub()
    {
        spraysStale = true;
        scrubbed = null;
        scrubTime = 0;
    }
}
