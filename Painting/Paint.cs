using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

sealed partial class Paint : IDisposable
{
    // How a stroke looks. Flags are saved and sent, so the values are fixed.
    [Flags]
    public enum Look : byte { Lit = 0, Glow = 1, Hard = 2 }

    // Positions are in the space of the surface so paint follows doors and vehicles.
    public readonly record struct Mark(Vector3 Point, Vector3 Normal, float Radius, Color32 Ink);
    public sealed class Stroke
    {
        public Guid Id = Guid.NewGuid();
        public string Author;
        public int Order;
        public int Sent;
        public Look Look;
        // The picture this belongs to, counted per session. Zero for paint that was loaded or came from another player.
        public int Piece;
        public readonly List<(string key, Mark mark)> Marks = new();
        public readonly List<Batch> Parts = new();
        public readonly Dictionary<Batch, List<int>> Removed = new();
        public bool Wiping => Marks.Count > 0 && Marks[0].mark.Radius < 0;
        public void Clear() { foreach (var part in Parts) part.Dispose(); Parts.Clear(); }
    }

    public sealed partial class Batch : IDisposable
    {
        public readonly Surface Surface;
        // Null for the wet film.
        public readonly Stroke Stroke;
        readonly bool shaded;
        readonly MeshRenderer renderer;
        bool shown = true;
        readonly GameObject obj;
        readonly Mesh mesh;
        readonly List<Vector3> pos = new();
        readonly List<Vector2> uv = new();
        readonly List<Color32> colors = new();
        readonly List<byte> opacity = new();
        readonly List<Vector3> normals = new();
        readonly List<Vector3> shading = new();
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
        public void Sort(int order) { if (renderer != null) renderer.sortingOrder = Math.Min(32000, order); }

        public void Show(bool visible)
        {
            if (shown == visible || renderer == null) return;
            renderer.enabled = shown = visible;
        }

        // Lit paint and the wet film need normals, glowing paint does not.
        public Batch(Surface surface, Material ink, int order, bool shaded, Stroke stroke)
        {
            Surface = surface;
            Stroke = stroke;
            this.shaded = shaded;
            bool water = stroke == null;
            if (!water) surface.Batches.Add(this);
            obj = new GameObject(water ? "Drip water" : "Drip pigment");
            obj.transform.SetParent(surface.Holder, false);
            mesh = new Mesh { name = water ? "Drip film" : "Drip stroke" };
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ink;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Adds what Stamper cut out for this mark.
        public void Stamp(Mark mark)
        {
            int start = pos.Count;
            var chunk = new Chunk { Start = start, End = start + Stamper.Points.Count };
            for (int i = 0; i < Stamper.Points.Count; i++)
            {
                var vertex = Stamper.Points[i];
                if (pos.Count == 0) extent = new Bounds(vertex, Vector3.zero);
                chunk.Grow(vertex, i == 0);
                pos.Add(vertex);
                normals.Add(Stamper.Normals[i]);
                if (shaded) shading.Add(Stamper.Shading[i]);
                opacity.Add(mark.Ink.a);
                uv.Add(Stamper.Uv[i]);
                colors.Add(mark.Ink);
            }
            if (mark.Ink.a != 0) chunk.Live = Stamper.Points.Count;
            foreach (int i in Stamper.Faces) indices.Add(start + i);
            extent.Encapsulate(new Vector3(chunk.MinX, chunk.MinY, chunk.MinZ));
            extent.Encapsulate(new Vector3(chunk.MaxX, chunk.MaxY, chunk.MaxZ));
            chunks.Add(chunk);
            Dirty = true;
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
            if (Dirty && pos.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            if (times != null && (Dirty || retimed))
            {
                if (Dirty) mesh.vertices = pos.ToArray();
                mesh.uv2 = times.ToArray();
                retimed = false;
                if (!Dirty) return;
            }
            if (recolor && !Dirty) mesh.colors32 = colors.ToArray();
            recolor = false;
            if (!Dirty) return;
            if (times == null) mesh.vertices = pos.ToArray();
            if (shaded) mesh.normals = shading.ToArray();
            mesh.uv = uv.ToArray();
            mesh.colors32 = colors.ToArray();
            mesh.triangles = indices.ToArray();
            mesh.RecalculateBounds();
            Dirty = false;
        }

        public void Dispose()
        {
            Surface.Batches.Remove(this);
            Object.Destroy(obj);
            Object.Destroy(mesh);
        }
    }

    readonly List<Stroke> strokes = new();
    readonly Stack<Stroke> redo = new();
    readonly Dictionary<string, Surface> surfaces = new();
    readonly HashSet<Batch> dirty = new();
    // One material per Look value.
    readonly Material[] inks = new Material[4];
    readonly Texture2D soft, hard;
    readonly string path;
    Stroke active;
    int piece = 1;
    public int Count => strokes.Count;
#if DEBUG
    public string FilePath => path;
    public Look LooksOf(int stroke) => strokes[stroke].Look;
    public int SurfaceCount => strokes.SelectMany(s => s.Parts).Select(p => p.Surface).Distinct().Count();
    public int MarkCount => strokes.Sum(s => s.Marks.Count);
    public int Clear()
    {
        int count = strokes.Count;
        End();
        while (strokes.Count > 0) Drop(strokes[^1]);
        redo.Clear();
        return count;
    }
#endif

    public Paint(string folder)
    {
        path = folder == null ? null : Path.Combine(folder, "Drip.bin");
        soft = Dot(87, r => 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .97f, r)), .45f, .24f);
        hard = Dot(88, r => 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, .9f, r)), .08f, 0);
        for (int look = 0; look < inks.Length; look++)
        {
            var dot = ((Look)look & Look.Hard) != 0 ? hard : soft;
            inks[look] = ((Look)look & Look.Glow) != 0 ? new Material(Shader.Find("Sprites/Default")) { mainTexture = dot } : LitInk(dot);
        }
        // Loading the shaders takes a moment, which would show at the first stroke.
        if (StartWater()) StartGloss();
        if (File.Exists(path)) Load();
        Connect();
    }

    static Texture2D Dot(int seed, Func<float, float> density, float roughness, float specks)
    {
        var texture = new Texture2D(128, 128, TextureFormat.RGBA32, true);
        var random = new System.Random(seed);
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / 64;
                float grain = (float)random.NextDouble();
                float a = density(r) * (1 - roughness + roughness * grain);
                if (r > .6f && grain > .955f && r < .98f) a += specks;
                texture.SetPixel(x, y, new Color(1, 1, 1, a));
            }
        texture.Apply(true, true);
        return texture;
    }

    // Sprites/Default ignores the light, which makes paint shine at night. The particle shader takes the light of
    // the scene and still multiplies the vertex colors.
    public static Material LitInk(Texture2D dot)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
        if (shader == null)
        {
            MelonLoader.MelonLogger.Warning("Drip found no lit shader, all paint glows");
            return new Material(Shader.Find("Sprites/Default")) { mainTexture = dot };
        }
        var ink = new Material(shader) { mainTexture = dot, renderQueue = 3000 };
        ink.SetTexture("_BaseMap", dot);
        ink.SetColor("_BaseColor", Color.white);
        ink.SetFloat("_Surface", 1);
        ink.SetFloat("_SrcBlend", 5);
        ink.SetFloat("_DstBlend", 10);
        ink.SetFloat("_ZWrite", 0);
        ink.SetFloat("_Cull", 0);
        ink.SetFloat("_Smoothness", .2f);
        ink.SetOverrideTag("RenderType", "Transparent");
        ink.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        return ink;
    }

    string Remember(Surface surface)
    {
        surfaces[surface.Key] = surface;
        return surface.Key;
    }

    readonly List<Surface> beside = new();

    // Without an owner the mark belongs to the stroke of the current mouse press.
    public Guid Dab(Hit hit, float radius, Color color, Look look = Look.Lit, Guid owner = default)
    {
        if (owner == default && active == null)
        {
            active = new Stroke { Author = NativeBus.LocalPlayerId, Look = look, Piece = piece };
            Insert(active);
            redo.Clear();
        }
        var stroke = owner == default ? active : byId[owner];
        var mark = hit.Surface.Mark(hit.Point, hit.Normal, radius, color);
        fresh = true;
        Draw(stroke, hit.Surface, mark, stroke.Order);
        stroke.Marks.Add((Remember(hit.Surface), mark));
        // An object is built from several models, and a mark across their seam belongs on each of them.
        if (owner == default)
        {
            Surfaces.Around(hit.Point, radius, hit.Surface, beside);
            foreach (var surface in beside)
            {
                mark = surface.Mark(hit.Point, hit.Normal, radius, color);
                if (Draw(stroke, surface, mark, stroke.Order)) stroke.Marks.Add((Remember(surface), mark));
            }
        }
        fresh = false;
        pending.Add(stroke);
        return stroke.Id;
    }

    bool Draw(Stroke stroke, Surface surface, Mark mark, int order)
    {
        if (!surface.Alive) return false;
        if (mark.Radius < 0) return Erase(surface, mark, stroke, null);
        var part = stroke.Parts.FindLast(p => p.Surface == surface);
        if (part == null && surface is ColliderSurface box && !Targets.Visible(box.Collider, surface.Transform.TransformPoint(mark.Point), false))
            return false;
        if (!Stamper.Build(surface, mark)) return false;
        if (part == null || part.Full)
        {
            part = new Batch(surface, inks[(int)stroke.Look], Math.Min(32000, order), (stroke.Look & Look.Glow) == 0, stroke);
            stroke.Parts.Add(part);
            if (surface is ModelSurface model && painted.Add(model)) models.Add(model);
        }
        part.Stamp(mark);
        dirty.Add(part);
        if (fresh) Shine(surface, mark, stroke);
        return true;
    }

    // Paint is a child of its object but not part of its LODGroup, so it has to disappear together with the object.
    readonly HashSet<ModelSurface> painted = new();
    readonly List<ModelSurface> models = new();
    int checkedModel;

    public void Follow(Camera camera)
    {
        if (models.Count == 0) return;
        var eye = camera.transform.position;
        float view = 2 * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) / QualitySettings.lodBias;
        for (int i = Math.Min(24, models.Count); i > 0 && models.Count > 0; i--)
        {
            checkedModel = (checkedModel + 1) % models.Count;
            var model = models[checkedModel];
            if (!model.Alive || model.Batches.Count == 0)
            {
                painted.Remove(model);
                models.RemoveAt(checkedModel);
                continue;
            }
            bool visible = model.Renderer.enabled && !model.Renderer.forceRenderingOff;
            if (visible && model.CullHeight > 0)
            {
                float range = model.CullSize / (model.CullHeight * view);
                visible = (model.Transform.position - eye).sqrMagnitude < range * range;
            }
            foreach (var part in model.Batches) part.Show(visible);
        }
    }

    public void End() => active = null;

    // Z only reaches the current picture of this player.
    bool Reachable(Stroke s) => s.Piece == piece && s.Author == NativeBus.LocalPlayerId && (s.Wiping || s.Parts.Count > 0);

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
        else if (!forward && strokes.FindLast(Reachable) is { } last) Retract(last);
    }

    void Retract(Stroke stroke)
    {
        if (stroke.Sent > 0) SendChange(Removal(stroke.Id));
        Drop(stroke);
        redo.Push(stroke);
    }

    public bool HasPiece => strokes.Exists(s => !s.Wiping && Reachable(s));

    public void NewPiece()
    {
        End();
        redo.Clear();
        piece++;
    }

    // Sponge strokes stay: taking them back would bring older paint out again.
    public int DeletePiece()
    {
        End();
        var mine = strokes.FindAll(s => !s.Wiping && Reachable(s));
        for (int i = mine.Count - 1; i >= 0; i--) Retract(mine[i]);
        return mine.Count;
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
            w.Write("Drip4");
            var ids = strokes.SelectMany(s => s.Marks).Select(m => m.key).Distinct()
                .Select((key, i) => (key, i)).ToDictionary(x => x.key, x => x.i);
            w.Write(ids.Count);
            foreach (var key in ids.Keys) w.Write(key);
            w.Write(strokes.Count);
            foreach (var stroke in strokes)
            {
                w.Write(stroke.Author);
                w.Write((byte)stroke.Look);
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
        if (version is not ("Drip1" or "Drip2" or "Drip3" or "Drip4")) throw new InvalidDataException("Unknown Drip format");
        var names = Enumerable.Range(0, r.ReadInt32()).Select(_ => r.ReadString()).ToArray();
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var stroke = new Stroke { Author = version == "Drip1" ? NativeBus.LocalPlayerId : r.ReadString() };
            // Older files know only soft paint that ignores the light.
            stroke.Look = version == "Drip4" ? (Look)(r.ReadByte() & 3) : Look.Glow;
            int marks = r.ReadInt32();
            for (int j = 0; j < marks; j++)
                stroke.Marks.Add((names[r.ReadInt32()], new Mark(Read(r), Read(r), r.ReadSingle(),
                    new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()))));
            Insert(stroke);
            stroke.Sent = marks;
        }
        foreach (var name in names)
            if (Resolve(name) is ModelSurface model) model.Request();
        for (int i = 0; i < count; i++) Replay(strokes[i], i + 1);
        Flush();
    }

    Surface Resolve(string name)
    {
        if (surfaces.TryGetValue(name, out var existing) && (existing == null || existing.Alive)) return existing;
        return surfaces[name] = Surfaces.Resolve(name);
    }

    public void Dispose()
    {
        ClearShine();
        ClearWater();
        Disconnect();
        foreach (var stroke in strokes) stroke.Clear();
        foreach (var ink in inks) Object.Destroy(ink);
        Object.Destroy(soft); Object.Destroy(hard);
    }
}
