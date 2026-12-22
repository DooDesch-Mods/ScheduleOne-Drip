using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using N = System.Numerics;

namespace Drip;

// Copies the triangles of a renderer from the GPU. The game ships its meshes without a CPU copy, so
// Mesh.vertices is empty for almost everything in the world.
static class MeshReader
{
    public readonly record struct Part(int Submesh, bool BothSides);

    static readonly Dictionary<(int mesh, string parts), Task<Shape>> shared = new();

    public static void Reset() => shared.Clear();

    // toLocal is set for a static batch, whose vertices are in world space. With a core only triangles that close to
    // the upright axis are kept.
    public static Task<Shape> Start(Mesh mesh, List<Part> parts, Affine? toLocal, float core = 0)
    {
        if (toLocal != null) return Read(mesh, parts, toLocal, 0);
        var key = (mesh.GetInstanceID(), string.Join(",", parts.Select(p => p.Submesh + (p.BothSides ? "b" : ""))) + (core > 0 ? "core" : ""));
        if (!shared.TryGetValue(key, out var known)) shared[key] = known = Read(mesh, parts, null, core);
        return known;
    }

    readonly record struct Range(int Start, int Count, int Base, bool BothSides);

    static Task<Shape> Read(Mesh mesh, List<Part> parts, Affine? toLocal, float core)
    {
        if (mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32 ||
            mesh.GetVertexAttributeDimension(VertexAttribute.Position) != 3)
            throw new InvalidDataException("unsupported vertex format");
        var ranges = new List<Range>();
        int first = int.MaxValue, last = 0;
        foreach (var part in parts)
        {
            if (part.Submesh >= mesh.subMeshCount) continue;
            var sub = mesh.GetSubMesh(part.Submesh);
            if (sub.topology != MeshTopology.Triangles || sub.indexCount < 3) continue;
            ranges.Add(new Range(sub.indexStart, sub.indexCount, sub.baseVertex, part.BothSides));
            first = Math.Min(first, sub.indexStart);
            last = Math.Max(last, sub.indexStart + sub.indexCount);
        }
        if (ranges.Count == 0) throw new InvalidDataException("no triangles");

        // A batch shares one huge mesh, so only the slice of this renderer is copied.
        bool wide = mesh.indexFormat == IndexFormat.UInt32;
        first &= ~1;
        int size = wide ? 4 : 2;
        var indices = Pull(mesh.GetIndexBuffer(), first * size, (last - first) * size);
        int lowest = int.MaxValue, highest = 0;
        foreach (var range in ranges)
            for (int i = range.Start; i < range.Start + range.Count; i++)
            {
                int index = Index(indices, i - first, wide) + range.Base;
                if (index < lowest) lowest = index;
                if (index > highest) highest = index;
            }
        if (lowest < 0 || highest >= mesh.vertexCount) throw new InvalidDataException("index out of range");

        int stream = mesh.GetVertexAttributeStream(VertexAttribute.Position);
        int offset = mesh.GetVertexAttributeOffset(VertexAttribute.Position);
        int stride = mesh.GetVertexBufferStride(stream);
        var vertices = Pull(mesh.GetVertexBuffer(stream), lowest * stride, (highest - lowest + 1) * stride);

        return Task.Run(() =>
        {
            var points = new N.Vector3[highest - lowest + 1];
            for (int i = 0, at = offset; i < points.Length; i++, at += stride)
            {
                var p = new N.Vector3(BitConverter.ToSingle(vertices, at), BitConverter.ToSingle(vertices, at + 4), BitConverter.ToSingle(vertices, at + 8));
                points[i] = toLocal is { } local ? local.Point(p) : p;
            }
            // Mirrored space turns the winding around.
            bool Outside(int i) => points[i].X * points[i].X + points[i].Z * points[i].Z > core * core;
            bool mirrored = toLocal is { } m && m.Determinant < 0;
            var faces = new List<int>();
            foreach (var range in ranges)
                for (int i = range.Start - first; i + 2 < range.Start - first + range.Count; i += 3)
                {
                    int a = Index(indices, i, wide) + range.Base - lowest;
                    int b = Index(indices, i + 1, wide) + range.Base - lowest;
                    int c = Index(indices, i + 2, wide) + range.Base - lowest;
                    if (a == b || b == c || a == c) continue;
                    if (core > 0 && (Outside(a) || Outside(b) || Outside(c))) continue;
                    if (mirrored) (b, c) = (c, b);
                    faces.Add(a); faces.Add(b); faces.Add(c);
                    if (range.BothSides) { faces.Add(a); faces.Add(c); faces.Add(b); }
                }
            return new Shape(points, faces.ToArray());
        });
    }

    static int Index(byte[] data, int i, bool wide) => wide ? BitConverter.ToInt32(data, i * 4) : BitConverter.ToUInt16(data, i * 2);

    static byte[] Pull(GraphicsBuffer buffer, int start, int length)
    {
        try
        {
            // The GPU copies in steps of four bytes.
            length = Math.Min((length + 3) & ~3, buffer.count * buffer.stride - start);
            if (start < 0 || length <= 0) throw new InvalidDataException("range outside the buffer");
            var data = new Il2CppStructArray<byte>(length);
            // GraphicsBuffer.GetData checks the element type through a method the game does not ship.
            buffer.InternalGetData(new Il2CppSystem.Array(data.Pointer), 0, start, length, 1);
            var copy = new byte[length];
            // An Il2Cpp array starts with a header of four pointers.
            Marshal.Copy(IntPtr.Add(data.Pointer, 4 * IntPtr.Size), copy, 0, length);
            return copy;
        }
        finally { buffer.Dispose(); }
    }
}
