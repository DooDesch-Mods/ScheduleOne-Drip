using UnityEngine;
using N = System.Numerics;

namespace Drip;

// Cuts the piece of a surface that one round mark covers. The result stays in these lists until the next call.
static class Stamper
{
    public static readonly List<Vector3> Points = new();
    // Normals compares directions for the sponge, Shading is the mesh normal the light is computed with.
    public static readonly List<Vector3> Normals = new(), Shading = new();
    public static readonly List<Vector2> Uv = new();
    public static readonly List<int> Faces = new();

    // Lifts the paint off the surface so the two do not flicker.
    const float Lift = .0016f, Facing = .48f;

    public static bool Build(Surface surface, Paint.Mark mark)
    {
        Points.Clear(); Normals.Clear(); Shading.Clear(); Uv.Clear(); Faces.Clear();
        int steps = mark.Radius > .065f ? 6 : 4;
        surface.Sync();
        if (surface is ModelSurface model) Cut(model, mark, steps);
        else Probe((ColliderSurface)surface, mark, steps);
        return Faces.Count > 0;
    }

    // Samples a collider with a grid of rays, clipping missing triangles at edges and wrapping curved surfaces.
    static void Probe(ColliderSurface surface, Paint.Mark mark, int steps)
    {
        var t = surface.Transform;
        Vector3 p = t.TransformPoint(mark.Point), n = t.TransformDirection(mark.Normal);
        Vector3 x = Vector3.Cross(Mathf.Abs(n.y) > .95f ? Vector3.forward : Vector3.up, n).normalized;
        Vector3 y = Vector3.Cross(n, x);
        int side = steps + 1;
        Span<int> grid = stackalloc int[49];
        float reach = Depth(mark);
        for (int j = 0; j <= steps; j++)
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps, v = (float)j / steps;
                int k = j * side + i;
                grid[k] = -1;
                Vector3 sample = p + ((2 * u - 1) * x + (2 * v - 1) * y) * mark.Radius;
                if (!surface.Collider.Raycast(new Ray(sample + n * reach, -n), out var h, reach * 2)
                    || Vector3.Dot(h.normal, n) < Facing) continue;
                grid[k] = Points.Count;
                var direction = t.InverseTransformDirection(h.normal);
                Points.Add(t.InverseTransformPoint(h.point + h.normal * Lift));
                Normals.Add(direction);
                Shading.Add(Vector3.Scale(direction, surface.Scale).normalized);
                Uv.Add(new Vector2(u, v));
            }
        for (int j = 0; j < steps; j++)
            for (int i = 0; i < steps; i++)
            {
                int k = j * side + i;
                int a = grid[k], b = grid[k + 1], c = grid[k + side], d = grid[k + side + 1];
                Triangle(a, b, c);
                Triangle(c, b, d);
            }
    }

    static void Triangle(int a, int b, int c)
    {
        if (a < 0 || b < 0 || c < 0) return;
        Faces.Add(a); Faces.Add(b); Faces.Add(c);
    }

    static float Depth(Paint.Mark mark) => .008f + mark.Radius * .62f;

    static readonly List<int> hits = new();
    static readonly Dictionary<(int, int, int), int> welded = new();
    static readonly List<N.Vector3> corners = new(), sums = new();

    // Clips the drawn triangles to the mark. x and y run from -1 to 1 across it, z is the depth in metres.
    static void Cut(ModelSurface surface, Paint.Mark mark, int steps)
    {
        var shape = surface.Load();
        if (shape == null || Math.Abs(surface.ToWorld.Determinant) < 1e-12f) return;
        var t = surface.Transform;
        N.Vector3 p = surface.ToWorld.Point(mark.Point.N()), n = t.TransformDirection(mark.Normal).N();
        var x = N.Vector3.Normalize(N.Vector3.Cross(Math.Abs(n.Y) > .95f ? N.Vector3.UnitZ : N.Vector3.UnitY, n));
        var y = N.Vector3.Cross(n, x);
        float radius = mark.Radius, depth = Depth(mark);

        var center = surface.ToLocal.Point(p);
        var extent = N.Vector3.Abs(surface.ToLocal.Vector(x * radius)) + N.Vector3.Abs(surface.ToLocal.Vector(y * radius)) +
                     N.Vector3.Abs(surface.ToLocal.Vector(n * depth));
        shape.Query(center - extent, center + extent, hits);
        if (hits.Count == 0) return;

        welded.Clear(); corners.Clear(); sums.Clear();
        Span<N.Vector3> whole = stackalloc N.Vector3[16];
        Span<N.Vector3> strip = stackalloc N.Vector3[16];
        Span<N.Vector3> cell = stackalloc N.Vector3[16];
        Span<N.Vector3> spare = stackalloc N.Vector3[16];
        float size = 2f / steps;
        foreach (int triangle in hits)
        {
            shape.Corners(triangle, out var a, out var b, out var c);
            var normal = surface.ToLocal.Transposed(N.Vector3.Cross(b - a, c - a));
            float length = normal.Length();
            if (length < 1e-20f) continue;
            normal /= length;
            if (N.Vector3.Dot(normal, n) < Facing) continue;
            whole[0] = Flat(surface.ToWorld.Point(a)); whole[1] = Flat(surface.ToWorld.Point(b)); whole[2] = Flat(surface.ToWorld.Point(c));
            int count = 3;
            count = Clip(whole, count, spare, N.Vector3.UnitX, 1);
            count = Clip(whole, count, spare, -N.Vector3.UnitX, 1);
            count = Clip(whole, count, spare, N.Vector3.UnitY, 1);
            count = Clip(whole, count, spare, -N.Vector3.UnitY, 1);
            count = Clip(whole, count, spare, N.Vector3.UnitZ, depth);
            count = Clip(whole, count, spare, -N.Vector3.UnitZ, depth);
            if (count < 3) continue;
            // Cells keep enough vertices on a large flat triangle for the sponge to take off a part of the mark.
            float minX = 1, maxX = -1;
            for (int i = 0; i < count; i++) { minX = Math.Min(minX, whole[i].X); maxX = Math.Max(maxX, whole[i].X); }
            for (int i = Column(minX, true); i <= Column(maxX, false); i++)
            {
                whole[..count].CopyTo(strip);
                int cut = Clip(strip, count, spare, N.Vector3.UnitX, -1 + (i + 1) * size);
                cut = Clip(strip, cut, spare, -N.Vector3.UnitX, 1 - i * size);
                if (cut < 3) continue;
                float minY = 1, maxY = -1;
                for (int j = 0; j < cut; j++) { minY = Math.Min(minY, strip[j].Y); maxY = Math.Max(maxY, strip[j].Y); }
                for (int j = Column(minY, true); j <= Column(maxY, false); j++)
                {
                    strip[..cut].CopyTo(cell);
                    int left = Clip(cell, cut, spare, N.Vector3.UnitY, -1 + (j + 1) * size);
                    left = Clip(cell, left, spare, -N.Vector3.UnitY, 1 - j * size);
                    if (left < 3) continue;
                    int origin = Weld(cell[0], normal), before = Weld(cell[1], normal);
                    for (int k = 2; k < left; k++)
                    {
                        int next = Weld(cell[k], normal);
                        if (origin != before && before != next && next != origin)
                        {
                            Faces.Add(origin); Faces.Add(before); Faces.Add(next);
                        }
                        before = next;
                    }
                }
            }
        }
        // A direction only turns, so it is carried without the scale. Unity does the same for Mark.Normal.
        var turn = t.rotation;
        var axisX = (turn * Vector3.right).N(); var axisY = (turn * Vector3.up).N(); var axisZ = (turn * Vector3.forward).N();
        for (int i = 0; i < corners.Count; i++)
        {
            var normal = N.Vector3.Normalize(sums[i]);
            var world = p + (x * corners[i].X + y * corners[i].Y) * radius + n * corners[i].Z + normal * Lift;
            Points.Add(surface.ToLocal.Point(world).U());
            Normals.Add(new N.Vector3(N.Vector3.Dot(axisX, normal), N.Vector3.Dot(axisY, normal), N.Vector3.Dot(axisZ, normal)).U());
            Shading.Add(N.Vector3.Normalize(surface.ToWorld.Transposed(normal)).U());
            Uv.Add(new Vector2 { x = corners[i].X * .5f + .5f, y = corners[i].Y * .5f + .5f });
        }

        N.Vector3 Flat(N.Vector3 world)
        {
            var d = world - p;
            return new N.Vector3(N.Vector3.Dot(d, x) / radius, N.Vector3.Dot(d, y) / radius, N.Vector3.Dot(d, n));
        }

        int Column(float v, bool low)
        {
            float at = (v + 1) / size;
            return Math.Clamp((int)MathF.Floor(low ? at + 1e-4f : at - 1e-4f), 0, steps - 1);
        }

        int Weld(N.Vector3 corner, N.Vector3 normal)
        {
            var key = ((int)MathF.Round(corner.X * 1024), (int)MathF.Round(corner.Y * 1024), (int)MathF.Round(corner.Z / radius * 1024));
            if (welded.TryGetValue(key, out int index)) { sums[index] += normal; return index; }
            welded[key] = index = corners.Count;
            corners.Add(corner);
            sums.Add(normal);
            return index;
        }
    }

    // Keeps the part of a convex polygon where dot(point, plane) <= limit.
    static int Clip(Span<N.Vector3> polygon, int count, Span<N.Vector3> spare, N.Vector3 plane, float limit)
    {
        if (count < 3) return 0;
        int kept = 0;
        var previous = polygon[count - 1];
        float before = N.Vector3.Dot(previous, plane) - limit;
        for (int i = 0; i < count; i++)
        {
            var current = polygon[i];
            float now = N.Vector3.Dot(current, plane) - limit;
            if (before <= 0 != now <= 0 && kept < spare.Length)
                spare[kept++] = previous + (current - previous) * (before / (before - now));
            if (now <= 0 && kept < spare.Length) spare[kept++] = current;
            previous = current;
            before = now;
        }
        spare[..kept].CopyTo(polygon);
        return kept;
    }
}
