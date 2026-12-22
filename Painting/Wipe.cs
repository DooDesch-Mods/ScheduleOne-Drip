using UnityEngine;

namespace Drip;

sealed partial class Paint
{
    // Negative radius marks are strokes of the sponge. Only older layers are affected.
    public const float WipeRadius = .119f;
    readonly List<Surface> reached = new();

    // The sponge covers everything around the point, also paint of older versions on the collider of a model.
    public bool Scrub(Hit hit, List<Color32> picked)
    {
        reached.Clear();
        foreach (var surface in surfaces.Values)
            if (surface != null && surface.Batches.Count > 0 && surface.Alive && surface.Near(hit.Point, WipeRadius)) reached.Add(surface);
        var stroke = active ?? new Stroke { Author = NativeBus.LocalPlayerId, Piece = piece };
        bool touched = false;
        foreach (var surface in reached)
        {
            Vector3 point = hit.Point, normal = hit.Normal;
            // A collider can stand well in front of its model, so its paint is found along the line of sight.
            if (surface is ColliderSurface && surface != hit.Surface)
            {
                if (!surface.Raycast(new Ray(point + normal * .25f, -normal), .3f, out var outer) || Vector3.Dot(outer.Normal, normal) < .5f) continue;
                point = outer.Point;
                normal = outer.Normal;
            }
            var wipe = surface.Mark(point, normal, -WipeRadius, default);
            if (!Erase(surface, wipe, stroke, picked)) continue;
            stroke.Marks.Add((surface.Key, wipe));
            touched = true;
        }
        if (!touched) return false;
        if (active == null)
        {
            active = stroke;
            Insert(active);
            redo.Clear();
        }
        pending.Add(active);
        return true;
    }

    bool Erase(Surface surface, Mark mark, Stroke stroke, List<Color32> picked)
    {
        surface.Sync();
        var scale = surface.Scale;
        if (Mathf.Abs(scale.x * scale.y * scale.z) < 1e-12f) return false;
        bool touched = false;
        Dull(surface, mark.Point, -mark.Radius);
        foreach (var part in surface.Batches)
        {
            if (stroke.Order != 0 && part.Stroke.Order >= stroke.Order) continue;
            if (!part.Wipe(stroke, mark, surface.World, scale, out var color)) continue;
            dirty.Add(part);
            if (picked != null && !picked.Contains(color)) picked.Add(color);
            touched = true;
        }
        return touched;
    }

    void Reapply()
    {
        foreach (var stroke in strokes)
            foreach (var part in stroke.Parts)
                if (part.Surface.Alive) { part.Restore(); dirty.Add(part); }
        foreach (var stroke in strokes)
            if (stroke.Wiping)
            {
                stroke.Removed.Clear();
                Replay(stroke, stroke.Order);
            }
    }

#if DEBUG
    public int Pigment => strokes.Sum(s=>s.Parts.Sum(p=>p.Remaining));
    public bool LiveCounted => strokes.All(s => s.Parts.All(p => p.LiveCounted));
#endif
}
