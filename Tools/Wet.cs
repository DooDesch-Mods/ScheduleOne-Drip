using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    sealed class Patch
    {
        public Surface Surface;
        public Vector3 Point, Normal;
        public float Last, Amount, Radius;
    }

    readonly List<Patch> wetPaint = new();
    const float DryTime = 7f;
    // A quick pass leaves little paint by time alone. Each return to a wet spot adds this, so the fourth pass runs.
    const float PassDose = .156f, PassGap = .12f;

    Patch Deposit(Hit hit, float radius, float dt)
    {
        var surface = hit.Surface;
        surface.Sync();
        var p = surface.Transform.InverseTransformPoint(hit.Point);
        var normal = surface.Transform.InverseTransformDirection(hit.Normal);
        var scale = surface.Scale;
        float dose = dt * pressure;
        float now = Time.time, closest = float.MaxValue;
        Patch patch = null;
        for (int i = wetPaint.Count - 1; i >= 0; i--)
        {
            var spot = wetPaint[i];
            if (now - spot.Last >= DryTime) { wetPaint.RemoveAt(i); continue; }
            if (spot.Surface != surface || Vector3.Dot(normal, spot.Normal) < .8f) continue;
            var delta = Vector3.Scale(p - spot.Point, scale);
            float reach = (radius + spot.Radius) * .4f;
            float d = delta.sqrMagnitude;
            if (d >= closest || d > reach * reach) continue;
            patch = spot;
            closest = d;
        }
        if (patch == null)
        {
            if (wetPaint.Count >= 1024) wetPaint.RemoveAt(0);
            patch = new Patch { Surface = surface, Point = p, Normal = normal, Radius = radius };
            wetPaint.Add(patch);
        }
        else if (now - patch.Last > PassGap) dose += PassDose * pressure * (.92f + .16f * (float)random.NextDouble());
        patch.Amount = Mathf.Min(.6f, patch.Amount * Mathf.Clamp01(1 - (now - patch.Last) / DryTime) + dose);
        patch.Last = now;
        return patch;
    }

    // The paint running down came from around the spot, so its neighbours do not all run in the same pass.
    void Relieve(Patch source)
    {
        var scale = source.Surface.Scale;
        foreach (var spot in wetPaint)
        {
            float reach = (source.Radius + spot.Radius) * 1.5f;
            if (spot != source && spot.Surface == source.Surface &&
                Vector3.Scale(spot.Point - source.Point, scale).sqrMagnitude < reach * reach) spot.Amount *= .5f;
        }
    }

    void Dry(Hit hit)
    {
        var surface = hit.Surface;
        surface.Sync();
        var p = surface.Transform.InverseTransformPoint(hit.Point);
        var scale = surface.Scale;
        var normal = surface.Transform.InverseTransformDirection(hit.Normal);
        wetPaint.RemoveAll(s => s.Surface == surface && Vector3.Dot(s.Normal, normal) > .62f &&
            Vector3.Scale(p - s.Point, scale).sqrMagnitude <= Paint.WipeRadius * Paint.WipeRadius);
    }
}
