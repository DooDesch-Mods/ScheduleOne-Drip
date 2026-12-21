using UnityEngine;

namespace Drip;

sealed partial class Paint
{
    // Negative radius marks are strokes of the sponge. Only older layers are affected.
    public const float WipeRadius = .119f;
    public bool Scrub(RaycastHit hit, List<Color32> picked)
    {
        var surface = hit.collider;
        var t = surface.transform;
        var wipe = new Mark(t.InverseTransformPoint(hit.point), t.InverseTransformDirection(hit.normal), -WipeRadius, default);
        var stroke = active ?? new Stroke { Author = NativeBus.LocalPlayerId };
        if (!Erase(surface, wipe, stroke, picked)) return false;
        if (active == null)
        {
            active = stroke;
            Insert(active);
            redo.Clear();
        }
        active.Marks.Add((Key(surface), wipe));
        pending.Add(active);
        return true;
    }

    bool Erase(Collider surface, Mark mark, Stroke stroke, List<Color32> picked)
    {
        bool touched = false;
        var t = surface.transform;
        var world = t.localToWorldMatrix;
        var scale = t.lossyScale;
        if (Mathf.Abs(scale.x * scale.y * scale.z) < 1e-12f) return false;
        foreach (var layer in strokes)
        {
            if (stroke.Order != 0 && layer.Order >= stroke.Order) continue;
            foreach (var part in layer.Parts)
            {
                if (part.Surface != surface || !part.Wipe(stroke, mark, world, scale, out var color)) continue;
                dirty.Add(part);
                if (picked != null && !picked.Contains(color)) picked.Add(color);
                touched = true;
            }
        }
        return touched;
    }

    void Reapply()
    {
        foreach (var stroke in strokes)
            foreach (var part in stroke.Parts)
                if (part.Surface != null) { part.Restore(); dirty.Add(part); }
        foreach (var stroke in strokes)
            if (stroke.Marks.Count > 0 && stroke.Marks[0].mark.Radius < 0)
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
