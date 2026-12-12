using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    sealed class Patch
    {
        public Collider Surface;
        public Vector3 Point, Normal;
        public float Last, Amount, Radius;
    }

    readonly List<Patch> wetPaint = new();
    const float DryTime = 7f;

    Patch Deposit(RaycastHit hit, float radius, float dose)
    {
        var surface = hit.collider;
        var t = surface.transform;
        var p = t.InverseTransformPoint(hit.point);
        var normal = t.InverseTransformDirection(hit.normal);
        var scale = t.lossyScale;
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
        patch.Amount = Mathf.Min(.6f, patch.Amount * Mathf.Clamp01(1 - (now - patch.Last) / DryTime) + dose);
        patch.Last = now;
        return patch;
    }

    void Dry(RaycastHit hit)
    {
        var surface = hit.collider;
        var t = surface.transform;
        var p = t.InverseTransformPoint(hit.point);
        var scale = t.lossyScale;
        var normal = t.InverseTransformDirection(hit.normal);
        wetPaint.RemoveAll(s => s.Surface == surface && Vector3.Dot(s.Normal, normal) > .62f &&
            Vector3.Scale(p - s.Point, scale).sqrMagnitude <= Paint.WipeRadius * Paint.WipeRadius);
    }
}
