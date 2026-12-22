using System.Diagnostics;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Growing;
using Il2CppScheduleOne.Instancing;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;
using Avatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using Object = UnityEngine.Object;

namespace Drip;

// Finds the drawn models around the player. More than half of them have no collider of their own, so physics alone
// misses them: a grid over the scene's renderers covers the fixed world, colliders lead to everything that moves or spawns.
static class Surfaces
{
    // How far the tools reach, plus the way the player walks between two gathers.
    public const float Reach = 3.8f;
    const float Range = Reach + .8f, Cell = 4;

    static readonly int Invisible = LayerMask.NameToLayer("Invisible");
    static readonly Dictionary<int, ModelSurface> models = new();
    static readonly Dictionary<int, ColliderSurface> colliders = new();
    static readonly Dictionary<int, Finish> finishes = new();
    static readonly Dictionary<int, Detail> details = new();
    static readonly List<ModelSurface> near = new();

    static Il2CppArrayBase<MeshRenderer> scene;
    static int scanned;
    static float[] boxes;
    static readonly Dictionary<long, List<int>> grid = new();
    static readonly List<int> vast = new();

    static readonly Dictionary<int, int> roots = new();
    static readonly Dictionary<int, (float until, List<MeshRenderer> parts)> props = new();

    static float nextGather;
    static Vector3 gathered;
    static int visit;

    // Near models that only their collider can stand in for.
    public static bool AnyUnreadable { get; private set; }
#if DEBUG
    public static string Status => $"near {near.Count} pending {near.Count(s => s.Pending)} unreadable {near.Count(s => s.Unreadable)} scanned {scanned}/{scene?.Length ?? 0}";
    public static bool Settled => scene != null && scanned >= scene.Length && near.Count > 0 && newRenderers.Count + newColliders.Count == 0 && near.All(s => s.Requested);
    public static double GatherMs, ReadMs;

    // Lets a probe aim from a place the player is not at.
    public static void Focus(Vector3 eye)
    {
        while (scene == null || scanned < scene.Length) Scan(1000);
        Gather(eye);
        Identify(eye, 1000);
    }
#endif

    public static void Reset()
    {
        models.Clear(); colliders.Clear(); finishes.Clear(); details.Clear(); near.Clear();
        grid.Clear(); vast.Clear(); roots.Clear(); props.Clear();
        newRenderers.Clear(); newColliders.Clear(); trees.Clear();
        MeshReader.Reset();
        scene = null;
        boxes = null;
        scanned = 0;
        nextGather = 0;
        AnyUnreadable = false;
    }

    public static ColliderSurface Get(Collider collider)
    {
        int id = collider.GetInstanceID();
        if (!colliders.TryGetValue(id, out var known)) colliders[id] = known = new ColliderSurface(collider);
        return known;
    }

    // Null when paint does not stick to this renderer.
    public static ModelSurface Get(MeshRenderer renderer)
    {
        int id = renderer.GetInstanceID();
        if (!models.TryGetValue(id, out var known)) models[id] = known = Create(renderer);
        return known;
    }

    public static bool Body(Component c) => c.GetComponentInParent<Player>() != null ||
        c.GetComponentInParent<NPC>() != null || c.GetComponentInParent<Avatar>() != null;

    static ModelSurface Create(MeshRenderer renderer)
    {
        if (renderer.gameObject.layer == Invisible || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
            renderer.name.StartsWith("Drip", StringComparison.Ordinal)) return null;
        var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null || mesh.vertexCount == 0) return null;
        // Everything below the camera is a held item.
        if (Body(renderer) || renderer.GetComponentInParent<Plant>() != null || renderer.GetComponentInParent<Camera>() != null) return null;
        bool batched = renderer.isPartOfStaticBatch;
        int first = batched ? renderer.subMeshStartIndex : 0;
        var materials = renderer.sharedMaterials;
        int count = batched ? materials.Length : Math.Min(materials.Length, mesh.subMeshCount);
        var parts = new List<MeshReader.Part>();
        for (int i = 0; i < count; i++)
        {
            var finish = Classify(materials[i]);
            if (finish != Finish.None) parts.Add(new MeshReader.Part(first + i, finish == Finish.BothSides));
        }
        if (parts.Count == 0)
        {
            if (renderer.GetComponent<InstanceWorldObject>() == null) return null;
            parts.Add(new MeshReader.Part(0, false));
            // The game swaps these trees for coarser ones at a distance.
            return new ModelSurface(renderer, mesh, parts, false, true) { CullHeight = 1, CullSize = 90 };
        }
        var surface = new ModelSurface(renderer, mesh, parts, batched);
        var group = renderer.GetComponentInParent<LODGroup>();
        if (group == null) return surface;
        // Paint sits on the most detailed version, the one a player stands in front of.
        var detail = Levels(group);
        int id = renderer.GetInstanceID();
        if (detail.Coarse.Contains(id)) return null;
        if (detail.Fine.Contains(id)) { surface.CullHeight = detail.Height; surface.CullSize = detail.Size; }
        return surface;
    }

    sealed class Detail
    {
        public readonly HashSet<int> Fine = new(), Coarse = new();
        public float Height, Size;
    }

    static Detail Levels(LODGroup group)
    {
        int id = group.GetInstanceID();
        if (details.TryGetValue(id, out var known)) return known;
        var detail = details[id] = new Detail();
        var levels = group.GetLODs();
        for (int i = 0; i < levels.Length; i++)
        {
            detail.Height = levels[i].screenRelativeTransitionHeight;
            var renderers = levels[i].renderers;
            for (int j = 0; renderers != null && j < renderers.Length; j++)
                if (renderers[j] != null) (i == 0 ? detail.Fine : detail.Coarse).Add(renderers[j].GetInstanceID());
        }
        detail.Coarse.ExceptWith(detail.Fine);
        var scale = group.transform.lossyScale;
        detail.Size = group.size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        return detail;
    }

    enum Finish { None, Solid, BothSides }

    // Shaders of plants, liquids, weather, light effects, lettering and flat stand-ins.
    static readonly string[] loose =
    {
        "Grass", "Leaves", "Mushroom", "Water", "Fog", "Clouds", "Sky", "Flames", "Impostor", "Billboard",
        "TextMeshPro", "Hidden/", "Beam", "Heatmap", "MaskedFlat", "AppliedAdditive", "Hair", "InstancedLit"
    };

    static Finish Classify(Material material)
    {
        if (material == null) return Finish.None;
        int id = material.GetInstanceID();
        if (finishes.TryGetValue(id, out var known)) return known;
        return finishes[id] = Inspect(material);
    }

    static Finish Inspect(Material material)
    {
        string shader = material.shader.name, name = material.name;
        foreach (var word in loose)
            if (shader.Contains(word, StringComparison.OrdinalIgnoreCase)) return Finish.None;
        if (name.Contains("leaves", StringComparison.OrdinalIgnoreCase) || name.Contains("leafmat", StringComparison.OrdinalIgnoreCase)) return Finish.None;
        if (material.renderQueue >= 2900)
        {
            // See-through unlit quads are placement grids and light cones.
            if (shader.Contains("Unlit")) return Finish.None;
            // Stains and posters lie on a wall without writing depth: paint on that wall already covers them.
            if (material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") > 0) return Finish.None;
        }
        return material.HasProperty("_Cull") && material.GetFloat("_Cull") == 0 ? Finish.BothSides : Finish.Solid;
    }

    // Once per frame. Holding a tool turns on the search and reads the meshes in reach before they are painted.
    public static void Tick(Vector3 eye, bool active)
    {
        Surface.Frame++;
        Scan(active ? 6 : 1.5);
        if (!active) return;
        if (Time.time >= nextGather || (eye - gathered).sqrMagnitude > .16f)
        {
            var watch = Stopwatch.StartNew();
            Gather(eye);
#if DEBUG
            GatherMs = Math.Max(GatherMs, watch.Elapsed.TotalMilliseconds);
#endif
        }
        Identify(eye, 2);
        Preload(eye);
    }

    static void Scan(double budget)
    {
        if (scene == null)
        {
            scene = Object.FindObjectsOfType<MeshRenderer>(true);
            boxes = new float[scene.Length * 6];
            FindTrees();
            return;
        }
        if (scanned >= scene.Length) return;
        var watch = Stopwatch.StartNew();
        while (scanned < scene.Length && watch.Elapsed.TotalMilliseconds < budget)
            for (int end = Math.Min(scanned + 64, scene.Length); scanned < end; scanned++) Place(scanned);
        if (scanned >= scene.Length) nextGather = 0;
    }

    // Renderers of trees the graphics card places, with the spot each stands on. Null for one that is in the scene twice.
    static readonly Dictionary<int, Vector3?> trees = new();

    static void FindTrees()
    {
        trees.Clear();
        foreach (var tree in Object.FindObjectsOfType<InstanceWorldObject>(true))
        {
            var t = tree.transform;
            var renderer = tree.GetComponent<MeshRenderer>();
            if (renderer == null) continue;
            // A copy at the scene root is switched off as a whole, which hides it from a search by path.
            bool copy = t.parent == null || t.parent.parent == null;
            trees[renderer.GetInstanceID()] = copy ? null : t.position;
        }
    }

    static void Place(int i)
    {
        var renderer = scene[i];
        if (renderer == null) return;
        Vector3 c, e;
        if (trees.Count > 0 && trees.TryGetValue(renderer.GetInstanceID(), out var spot))
        {
            if (spot is not { } foot) return;
            c = foot + new Vector3(0, 2, 0);
            e = new Vector3(.5f, 4, .5f);
        }
        else
        {
            var b = renderer.bounds;
            (c, e) = (b.center, b.extents);
        }
        int at = i * 6;
        boxes[at] = c.x - e.x; boxes[at + 1] = c.y - e.y; boxes[at + 2] = c.z - e.z;
        boxes[at + 3] = c.x + e.x; boxes[at + 4] = c.y + e.y; boxes[at + 5] = c.z + e.z;
        int x0 = Slot(boxes[at]), x1 = Slot(boxes[at + 3]), z0 = Slot(boxes[at + 2]), z1 = Slot(boxes[at + 5]);
        if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 256) { vast.Add(i); return; }
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                long key = Pack(x, z);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }
    }

    static int Slot(float v) => (int)MathF.Floor(Math.Clamp(v, -1e6f, 1e6f) / Cell);
    static long Pack(int x, int z) => ((long)x << 32) | (uint)z;

    static readonly HashSet<int> seen = new();

    static void Gather(Vector3 eye)
    {
        nextGather = Time.time + .25f;
        gathered = eye;
        near.Clear();
        seen.Clear();
        newRenderers.Clear();
        newColliders.Clear();
        visit++;
        AnyUnreadable = false;
        for (int x = Slot(eye.x - Range); x <= Slot(eye.x + Range); x++)
            for (int z = Slot(eye.z - Range); z <= Slot(eye.z + Range); z++)
                if (grid.TryGetValue(Pack(x, z), out var list))
                    foreach (int i in list) Consider(i, eye);
        foreach (int i in vast) Consider(i, eye);
        foreach (var collider in Physics.OverlapSphere(eye, Range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!roots.TryGetValue(collider.GetInstanceID(), out int root)) { newColliders.Enqueue(collider); continue; }
            if (root == 0) continue;
            if (!props.TryGetValue(root, out var prop) || Time.time >= prop.until) newColliders.Enqueue(collider);
            foreach (var renderer in prop.parts ?? none) Offer(renderer, eye);
        }
    }

    // Looking at an object for the first time takes many calls into the game, so new ones wait here for their turn.
    static readonly Queue<MeshRenderer> newRenderers = new();
    static readonly Queue<Collider> newColliders = new();
    static readonly List<MeshRenderer> none = new();

    static void Identify(Vector3 eye, double budget)
    {
        var watch = Stopwatch.StartNew();
        while (newRenderers.Count + newColliders.Count > 0 && watch.Elapsed.TotalMilliseconds < budget)
        {
            if (newColliders.TryDequeue(out var collider)) { if (collider != null) Trace(collider, eye); }
            else if (newRenderers.Dequeue() is var renderer && renderer != null) Admit(Get(renderer), eye);
        }
    }

    static void Trace(Collider collider, Vector3 eye)
    {
        var top = Root(collider);
        int root = top == null ? 0 : top.GetInstanceID();
        roots[collider.GetInstanceID()] = root;
        if (root == 0 || props.TryGetValue(root, out var known) && Time.time < known.until) return;
        var parts = new List<MeshRenderer>(top.GetComponentsInChildren<MeshRenderer>());
        props[root] = (Time.time + 8, parts);
        foreach (var renderer in parts) Offer(renderer, eye);
    }

    static void Offer(MeshRenderer renderer, Vector3 eye)
    {
        if (renderer == null) return;
        if (models.TryGetValue(renderer.GetInstanceID(), out var surface)) Admit(surface, eye);
        else newRenderers.Enqueue(renderer);
    }

    static void Consider(int i, Vector3 eye)
    {
        if (!seen.Add(i)) return;
        int at = i * 6;
        float dx = Math.Max(Math.Max(boxes[at] - eye.x, eye.x - boxes[at + 3]), 0);
        float dy = Math.Max(Math.Max(boxes[at + 1] - eye.y, eye.y - boxes[at + 4]), 0);
        float dz = Math.Max(Math.Max(boxes[at + 2] - eye.z, eye.z - boxes[at + 5]), 0);
        if (dx * dx + dy * dy + dz * dz > Range * Range) return;
        Offer(scene[i], eye);
    }

    static void Admit(ModelSurface surface, Vector3 eye)
    {
        if (surface == null || surface.Visit == visit || !surface.Alive) return;
        surface.Visit = visit;
        if (!surface.Drawn || !surface.Near(eye, Range)) return;
        if (surface.Unreadable) AnyUnreadable = true;
        near.Add(surface);
    }

    // The object a collider belongs to when it can move or was spawned. The grid covers everything else.
    static Transform Root(Collider collider)
    {
        if (collider.TryCast<TerrainCollider>() != null || Body(collider)) return null;
        var body = collider.attachedRigidbody;
        if (body != null) return body.transform;
        for (var t = collider.transform; t != null; t = t.parent)
            if (t.name.EndsWith("(Clone)", StringComparison.Ordinal)) return t;
        return null;
    }

    static void Preload(Vector3 eye)
    {
        // A copy from the GPU waits for the frame in flight, so the meshes in reach are spread over several frames.
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalMilliseconds < 3)
        {
            ModelSurface next = null;
            float closest = float.MaxValue;
            foreach (var surface in near)
            {
                if (surface.Requested) { surface.Settle(); continue; }
                float gap = surface.GapSquared(eye);
                if (gap >= closest) continue;
                closest = gap;
                next = surface;
            }
            if (next == null) return;
            if (!next.Alive) { near.Remove(next); continue; }
            next.Request();
            if (next.Unreadable) AnyUnreadable = true;
#if DEBUG
            ReadMs = Math.Max(ReadMs, watch.Elapsed.TotalMilliseconds);
#endif
        }
    }

    public static bool Cast(Ray ray, float limit, out Hit best)
    {
        best = default;
        bool found = false;
        Refresh();
        Vector3 origin = ray.origin, direction = ray.direction;
        foreach (var surface in near)
        {
            if (!surface.Crosses(origin, direction, limit)) continue;
            if (!surface.Trace(origin, direction, limit, out var hit))
            {
                if (surface.Unreadable) AnyUnreadable = true;
                continue;
            }
            best = hit;
            limit = hit.Distance;
            found = true;
        }
        return found;
    }

    static int refreshed;

    // Brings the boxes of everything near up to date once per frame, so testing them takes no calls into the game.
    static void Refresh()
    {
        if (refreshed == Surface.Frame) return;
        refreshed = Surface.Frame;
        near.RemoveAll(s => !s.Alive);
        foreach (var surface in near) surface.Sync();
    }

    // Follows a surface on, or crosses to the model next to it.
    public static bool Follow(Surface surface, Ray ray, float limit, out Hit hit)
    {
        if (surface.Alive && surface.Raycast(ray, limit, out hit)) return true;
        return Cast(ray, limit, out hit);
    }

    public static void Around(Vector3 point, float radius, Surface except, List<Surface> found)
    {
        found.Clear();
        Refresh();
        foreach (var surface in near)
            if (surface != except && surface.GapSquared(point) <= radius * radius) found.Add(surface);
    }

    public static bool Unreadable(MeshRenderer renderer) =>
        models.TryGetValue(renderer.GetInstanceID(), out var surface) && surface != null && surface.Unreadable;

    // Finds the object of a stored key again, on this or another player's machine.
    public static Surface Resolve(string name)
    {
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
        string slot = name.Split(':')[^1];
        if (t != null && slot == ModelSurface.Suffix)
        {
            var renderer = t.GetComponent<MeshRenderer>();
            if (renderer != null && Get(renderer) is { } model) return model;
        }
        else if (t != null && int.TryParse(slot, out int number))
        {
            var components = t.GetComponents<Collider>();
            if (number >= 0 && number < components.Length) return Get(components[number]);
        }
        MelonLogger.Warning("Drip could not locate surface " + name);
        return null;
    }
}
