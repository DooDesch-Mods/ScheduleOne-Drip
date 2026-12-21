using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

sealed partial class Paint : IDisposable
{
    // Store positions in collider space so paint follows doors and vehicles.
    readonly record struct Mark(Vector3 Point, Vector3 Normal, float Radius, Color32 Ink);
    sealed class Stroke
    {
        public Guid Id = Guid.NewGuid();
        public string Author;
        public int Order;
        public int Sent;
        public readonly List<(string key, Mark mark)> Marks = new();
        public readonly List<Batch> Parts = new();
        public readonly Dictionary<Batch, List<int>> Removed = new();
        public void Clear() { foreach (var part in Parts) part.Dispose(); Parts.Clear(); }
    }

    sealed partial class Batch : IDisposable
    {
        public readonly Collider Surface;
        readonly GameObject obj;
        readonly Mesh mesh;
        readonly List<Vector3> pos = new();
        readonly List<Vector2> uv = new();
        readonly List<Color32> colors = new();
        readonly List<byte> opacity = new();
        readonly List<Vector3> normals = new();
        Bounds extent;
        bool recolor;
        // One chunk per stamped mark. Wiping tests a chunk's box and live count before touching its vertices,
        // so the cost follows the paint near the sponge, not every layer ever sprayed on the surface.
        // The box is plain floats: every Vector3 or Bounds call is an interop call, and a wipe tests thousands of chunks.
        sealed class Chunk
        {
            public int Start, End, Live;
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

            public void Grow(Vector3 v, bool first)
            {
                if (first) { MinX = MaxX = v.x; MinY = MaxY = v.y; MinZ = MaxZ = v.z; return; }
                if (v.x < MinX) MinX = v.x; else if (v.x > MaxX) MaxX = v.x;
                if (v.y < MinY) MinY = v.y; else if (v.y > MaxY) MaxY = v.y;
                if (v.z < MinZ) MinZ = v.z; else if (v.z > MaxZ) MaxZ = v.z;
            }

            // Squared distance from a point to the box after scaling local axes to world size.
            public float GapSquared(Vector3 p, Vector3 scale)
            {
                float dx = Math.Max(Math.Max(MinX - p.x, p.x - MaxX), 0) * scale.x;
                float dy = Math.Max(Math.Max(MinY - p.y, p.y - MaxY), 0) * scale.y;
                float dz = Math.Max(Math.Max(MinZ - p.z, p.z - MaxZ), 0) * scale.z;
                return dx * dx + dy * dy + dz * dz;
            }
        }
        readonly List<Chunk> chunks = new();
        readonly List<int> indices = new();
        public bool Full => pos.Count >= 4000;
#if DEBUG
        public int Remaining => colors.Count(c=>c.a!=0);
        public bool LiveCounted => chunks.Sum(c => c.Live) == Remaining;
#endif
        public bool Dirty;
        public void Sort(int order) => obj.GetComponent<MeshRenderer>().sortingOrder = Math.Min(32000, order);

        public Batch(Collider surface, Material ink, int order, bool water = false)
        {
            Surface = surface;
            obj = new GameObject(water ? "Drip water" : "Drip pigment");
            obj.transform.SetParent(surface.transform, false);
            mesh = new Mesh { name = water ? "Drip film" : "Drip stroke" };
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ink;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Stamp(Mark mark)
        {
            var t = Surface.transform;
            Vector3 p = t.TransformPoint(mark.Point), n = t.TransformDirection(mark.Normal);
            Vector3 x = Vector3.Cross(Mathf.Abs(n.y) > .95f ? Vector3.forward : Vector3.up, n).normalized;
            Vector3 y = Vector3.Cross(n, x);
            // Probe the footprint, clipping missing triangles at edges and wrapping curved surfaces.
            int steps = mark.Radius > .065f ? 6 : 4;
            int side = steps + 1;
            Span<int> grid = stackalloc int[49];
            float reach = .008f + mark.Radius * .62f;
            var chunk = new Chunk { Start = pos.Count };
            for (int j = 0; j <= steps; j++)
                for (int i = 0; i <= steps; i++)
                {
                    float u = (float)i / steps, v = (float)j / steps;
                    int k = j * side + i;
                    grid[k] = -1;
                    Vector3 sample = p + ((2 * u - 1) * x + (2 * v - 1) * y) * mark.Radius;
                    if (!Surface.Raycast(new Ray(sample + n * reach, -n), out var h, reach * 2)
                        || Vector3.Dot(h.normal, n) < .48f) continue;
                    grid[k] = pos.Count;
                    var vertex = t.InverseTransformPoint(h.point + h.normal * .0016f);
                    if (pos.Count == 0) extent = new Bounds(vertex, Vector3.zero);
                    else extent.Encapsulate(vertex);
                    chunk.Grow(vertex, pos.Count == chunk.Start);
                    if (mark.Ink.a != 0) chunk.Live++;
                    pos.Add(vertex);
                    normals.Add(times == null ? t.InverseTransformDirection(h.normal) : Vector3.Scale(t.InverseTransformDirection(h.normal), t.lossyScale).normalized);
                    opacity.Add(mark.Ink.a);
                    uv.Add(new Vector2(u, v));
                    colors.Add(mark.Ink);
                }
            for (int j = 0; j < steps; j++)
                for (int i = 0; i < steps; i++)
                {
                    int k = j * side + i;
                    int a = grid[k], b = grid[k + 1], c = grid[k + side], d = grid[k + side + 1];
                    Triangle(a, b, c);
                    Triangle(c, b, d);
                }
            if (pos.Count > chunk.Start)
            {
                chunk.End = pos.Count;
                chunks.Add(chunk);
            }
            Dirty = true;
        }

        void Triangle(int a, int b, int c)
        {
            if (a < 0 || b < 0 || c < 0) return;
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        public bool Wipe(Stroke stroke, Mark wipe, Matrix4x4 world, Vector3 scale, out Color32 sample)
        {
            sample = default;
            Vector3 near = Vector3.Scale(extent.ClosestPoint(wipe.Point) - wipe.Point, scale);
            float radius = -wipe.Radius;
            if (near.sqrMagnitude > radius * radius) return false;
            bool touched = false;
            stroke.Removed.TryGetValue(this, out var removed);
            Vector3 normal = world.MultiplyVector(new Vector3(wipe.Normal.x / scale.x, wipe.Normal.y / scale.y, wipe.Normal.z / scale.z)).normalized;
            // A world offset is never shorter than its local offset times the smallest scale, so far vertices
            // are rejected without the matrix multiply.
            float shortest = Mathf.Min(Mathf.Abs(scale.x), Mathf.Min(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            float limit = radius * radius;
            for (int k = 0; k < chunks.Count; k++)
            {
                var chunk = chunks[k];
                if (chunk.Live == 0) continue;
                if (chunk.GapSquared(wipe.Point, scale) > limit) continue;
                for (int i = chunk.Start; i < chunk.End; i++)
                {
                    var c = colors[i];
                    if (c.a == 0) continue;
                    var vertexNormal = normals[i];
                    if (vertexNormal.x * wipe.Normal.x + vertexNormal.y * wipe.Normal.y + vertexNormal.z * wipe.Normal.z < .62f) continue;
                    var vertex = pos[i];
                    float lx = vertex.x - wipe.Point.x, ly = vertex.y - wipe.Point.y, lz = vertex.z - wipe.Point.z;
                    if ((lx * lx + ly * ly + lz * lz) * shortest * shortest > limit) continue;
                    var offset = world.MultiplyVector(new Vector3(lx, ly, lz));
                    if (offset.sqrMagnitude > limit || Mathf.Abs(Vector3.Dot(offset, normal)) > .032f) continue;
                    sample = c;
                    if (removed == null) stroke.Removed[this] = removed = new List<int>();
                    removed.Add(i);
                    c.a = 0;
                    colors[i] = c;
                    chunk.Live--;
                    touched = recolor = true;
                }
            }
            return touched;
        }

        void Revive(int i)
        {
            var c = colors[i];
            byte alpha = opacity[i];
            if (c.a == 0 && alpha != 0) ChunkOf(i).Live++;
            c.a = alpha;
            colors[i] = c;
        }

        Chunk ChunkOf(int i)
        {
            int low = 0, high = chunks.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (chunks[mid].Start <= i) low = mid; else high = mid - 1;
            }
            return chunks[low];
        }

        public void Restore(List<int> removed)
        {
            foreach (int i in removed) Revive(i);
            recolor = true;
        }

        public void Restore()
        {
            for (int i = 0; i < colors.Count; i++) Revive(i);
            recolor = true;
        }

        public void Flush()
        {
            if (times != null && (Dirty || retimed))
            {
                if (Dirty) mesh.vertices = pos.ToArray();
                mesh.uv2 = times.ToArray();
                retimed = false;
                if (!Dirty) return;
                mesh.normals = normals.ToArray();
            }
            if (recolor && !Dirty) mesh.colors32 = colors.ToArray();
            recolor = false;
            if (!Dirty) return;
            if (times == null) mesh.vertices = pos.ToArray();
            mesh.uv = uv.ToArray();
            mesh.colors32 = colors.ToArray();
            mesh.triangles = indices.ToArray();
            mesh.RecalculateBounds();
            Dirty = false;
        }

        public void Dispose() { Object.Destroy(obj); Object.Destroy(mesh); }
    }

    readonly List<Stroke> strokes = new();
    readonly Stack<Stroke> redo = new();
    readonly Dictionary<string, Collider> surfaces = new();
    readonly Dictionary<int, string> keys = new();
    readonly HashSet<Batch> dirty = new();
    readonly Material ink;
    readonly Texture2D texture;
    readonly string path;
    Stroke active;
    public int Count => strokes.Count;

    public Paint(string folder)
    {
        path = folder == null ? null : Path.Combine(folder, "Drip.bin");
        texture = new Texture2D(128, 128, TextureFormat.RGBA32, true);
        var random = new System.Random(87);
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / 64;
                float density = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .97f, r));
                float grain = (float)random.NextDouble();
                float a = density * (.55f + .45f * grain);
                if (r > .6f && grain > .955f && r < .98f) a += .24f;
                texture.SetPixel(x, y, new Color(1, 1, 1, a));
            }
        texture.Apply(true, true);
        ink = new Material(Shader.Find("Sprites/Default")) { mainTexture = texture };
        if (File.Exists(path)) Load();
        Connect();
    }

    string Key(Collider surface)
    {
        int id = surface.GetInstanceID();
        if (keys.TryGetValue(id, out var cached)) return cached;
        var t = surface.transform;
        var key = "";
        while (t != null)
        {
            key = "/" + Uri.EscapeDataString(t.name) + "#" + t.GetSiblingIndex() + key;
            t = t.parent;
        }
        var components = surface.GetComponents<Collider>();
        for (int i = 0; i < components.Length; i++)
            if (components[i] == surface) { key += ":" + i; break; }
        keys[id] = key;
        surfaces[key] = surface;
        return key;
    }

    public Guid Dab(RaycastHit hit, float radius, Color color, Guid owner = default)
    {
        var surface = hit.collider;
        if (owner == default && active == null)
        {
            active = new Stroke { Author = NativeBus.LocalPlayerId };
            Insert(active);
            redo.Clear();
        }
        var t = surface.transform;
        var mark = new Mark(t.InverseTransformPoint(hit.point), t.InverseTransformDirection(hit.normal), radius, color);
        var stroke = owner == default ? active : byId[owner];
        stroke.Marks.Add((Key(surface), mark));
        Draw(stroke, surface, mark, stroke.Order);
        pending.Add(stroke);
        return stroke.Id;
    }

    void Draw(Stroke stroke, Collider surface, Mark mark, int order)
    {
        if (mark.Radius < 0) { Erase(surface, mark, stroke, null); return; }
        var parts = stroke.Parts;
        if ((parts.Count == 0 || parts[^1].Surface != surface) &&
            !Targets.Visible(surface, surface.transform.TransformPoint(mark.Point))) return;
        if (parts.Count == 0 || parts[^1].Surface != surface || parts[^1].Full)
            parts.Add(new Batch(surface, ink, Math.Min(32000, order)));
        var part = parts[^1];
        part.Stamp(mark);
        dirty.Add(part);
    }

    public void End() => active = null;
    public void Undo(bool forward)
    {
        End();
        if (forward && redo.Count > 0)
        {
            var restored = redo.Pop();
            restored.Sent = 0;
            restored.Order = 0;
            restored.Id = Guid.NewGuid();
            Insert(restored);
            Replay(restored, restored.Order);
            pending.Add(restored);
        }
        else if (!forward && strokes.Count > 0)
        {
            var last = strokes.FindLast(s => s.Author == NativeBus.LocalPlayerId);
            if (last == null) return;
            if (last.Sent > 0) SendChange(Removal(last.Id));
            Drop(last);
            redo.Push(last);
        }
    }

    void Replay(Stroke stroke, int order)
    {
        foreach (var (key, mark) in stroke.Marks)
            if (surfaces.TryGetValue(key, out var surface) && surface != null)
                Draw(stroke, surface, mark, order);
    }

    public void Flush()
    {
        foreach (var part in dirty) part.Flush();
        dirty.Clear();
    }

    static void Write(BinaryWriter writer, Vector3 v)
    {
        writer.Write(v.x); writer.Write(v.y); writer.Write(v.z);
    }
    static Vector3 Read(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    // Called when the game saves, so paint is kept or lost together with the rest of the save.
    public void Save()
    {
        if (path == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var w = new BinaryWriter(File.Create(path + ".tmp")))
        {
            w.Write("Drip3");
            var ids = strokes.SelectMany(s => s.Marks).Select(m => m.key).Distinct()
                .Select((key, i) => (key, i)).ToDictionary(x => x.key, x => x.i);
            w.Write(ids.Count);
            foreach (var key in ids.Keys) w.Write(key);
            w.Write(strokes.Count);
            foreach (var stroke in strokes)
            {
                w.Write(stroke.Author);
                w.Write(stroke.Marks.Count);
                foreach (var (key, m) in stroke.Marks)
                {
                    w.Write(ids[key]); Write(w, m.Point); Write(w, m.Normal); w.Write(m.Radius);
                    w.Write(m.Ink.r); w.Write(m.Ink.g); w.Write(m.Ink.b); w.Write(m.Ink.a);
                }
            }
        }
        File.Move(path + ".tmp", path, true);
        MelonLoader.MelonLogger.Msg($"Drip saved {strokes.Count} strokes");
    }

    void Load()
    {
        using var r = new BinaryReader(File.OpenRead(path));
        string version = r.ReadString();
        if (version != "Drip1" && version != "Drip2" && version != "Drip3") throw new InvalidDataException("Unknown Drip format");
        var names = Enumerable.Range(0, r.ReadInt32()).Select(_ => r.ReadString()).ToArray();
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var stroke = new Stroke { Author = version == "Drip1" ? NativeBus.LocalPlayerId : r.ReadString() };
            int marks = r.ReadInt32();
            for (int j = 0; j < marks; j++)
                stroke.Marks.Add((names[r.ReadInt32()], new Mark(Read(r), Read(r), r.ReadSingle(),
                    new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()))));
            Insert(stroke);
            stroke.Sent = marks;
        }
        foreach (var name in names) Resolve(name);
        for (int i = 0; i < count; i++) Replay(strokes[i], i + 1);
        Flush();
    }

    Collider Resolve(string name)
    {
        if (surfaces.TryGetValue(name, out var existing)) return existing;
        string[] sections = name.Split('/');
        string root = Uri.UnescapeDataString(sections[1].Split('#')[0]);
        var t = GameObject.Find("/" + root)?.transform;
        if (t == null && root.EndsWith("(Clone)", StringComparison.Ordinal))
            t = GameObject.Find(root)?.transform;
        for (int j = 2; j < sections.Length && t != null; j++)
        {
            var fields = sections[j].Split('#', ':');
            fields[0] = Uri.UnescapeDataString(fields[0]);
            int index = int.Parse(fields[1]);
            var child = index < t.childCount ? t.GetChild(index) : null;
            t = child != null && child.name == fields[0] ? child : t.Find(fields[0]);
        }
        // Spawned camps are children of Map on the host and scene roots on peers.
        if (t == null)
        {
            for (int j = 2; j < sections.Length; j++)
            {
                string child = Uri.UnescapeDataString(sections[j].Split('#')[0]);
                if (!child.EndsWith("(Clone)", StringComparison.Ordinal)) continue;
                string suffix = string.Join("/", sections.Skip(j).Select(x => Uri.UnescapeDataString(x.Split('#')[0])));
                t = GameObject.Find("/" + suffix)?.transform;
                if (t != null) break;
            }
        }
        var components = t?.GetComponents<Collider>();
        int slot = int.Parse(name.Split(':')[^1]);
        if (components != null && slot >= 0 && slot < components.Length) return surfaces[name] = components[slot];
        MelonLoader.MelonLogger.Warning("Drip could not locate surface " + name);
        return surfaces[name] = null;
    }

    public void Dispose()
    {
        ClearWater();
        Disconnect();
        foreach (var stroke in strokes) stroke.Clear();
        Object.Destroy(ink); Object.Destroy(texture);
    }
}
