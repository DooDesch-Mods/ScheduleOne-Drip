using MelonLoader;
using UnityEngine;
using N = System.Numerics;

namespace Drip;

// A point on something paint can stick to.
struct Hit
{
    public Surface Surface;
    public Vector3 Point, Normal, Origin;
    public float Distance;
}

// A Unity matrix as plain columns: every Matrix4x4 and Vector3 method is an interop call, and paint needs thousands.
readonly struct Affine
{
    public readonly N.Vector3 X, Y, Z, T;
    public Affine(Matrix4x4 m)
    {
        X = new(m.m00, m.m10, m.m20);
        Y = new(m.m01, m.m11, m.m21);
        Z = new(m.m02, m.m12, m.m22);
        T = new(m.m03, m.m13, m.m23);
    }
    public N.Vector3 Vector(N.Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;
    public N.Vector3 Point(N.Vector3 v) => Vector(v) + T;
    // Multiplies with the transposed matrix, which carries normals through the inverse of this one.
    public N.Vector3 Transposed(N.Vector3 v) => new(N.Vector3.Dot(X, v), N.Vector3.Dot(Y, v), N.Vector3.Dot(Z, v));
    public float Determinant => N.Vector3.Dot(X, N.Vector3.Cross(Y, Z));
}

static class Convert3
{
    public static N.Vector3 N(this Vector3 v) => new(v.x, v.y, v.z);
    public static Vector3 U(this N.Vector3 v) => new() { x = v.X, y = v.Y, z = v.Z };
}

// What a mark belongs to. Marks are stored in the space of Transform, so paint follows doors and vehicles.
abstract class Surface
{
    // Advanced once per frame, so a surface reads its matrices at most once per frame.
    public static int Frame = 1;

    string key;
    int synced;
    public readonly Transform Transform;
    public readonly List<Paint.Batch> Batches = new();
    public Matrix4x4 World;
    public Vector3 Scale;
    public Affine ToWorld, ToLocal;

    protected Surface(Transform transform) { Transform = transform; }

    // The object the paint hangs on.
    public virtual Transform Holder => Transform;

    protected abstract string Slot { get; }
    public abstract bool Alive { get; }
    public abstract bool Raycast(Ray ray, float limit, out Hit hit);
    // Whether anything of this surface can lie within the radius of a world point.
    public abstract bool Near(Vector3 point, float radius);

    // The scene path plus the component on that object, the same on every player's machine.
    public string Key
    {
        get
        {
            if (key != null) return key;
            var path = "";
            for (var t = Transform; t != null; t = t.parent)
                path = "/" + Uri.EscapeDataString(t.name) + "#" + t.GetSiblingIndex() + path;
            return key = path + ":" + Slot;
        }
    }

    public void Sync()
    {
        if (synced == Frame || synced != 0 && Fixed) return;
        synced = Frame;
        World = Transform.localToWorldMatrix;
        Scale = Transform.lossyScale;
        ToWorld = new Affine(World);
        ToLocal = new Affine(Transform.worldToLocalMatrix);
        Moved();
    }

    protected virtual void Moved() { }
    protected virtual bool Fixed => false;

    public Paint.Mark Mark(Vector3 point, Vector3 normal, float radius, Color32 ink) =>
        new(Transform.InverseTransformPoint(point), Transform.InverseTransformDirection(normal), radius, ink);
}

// A physics collider: terrain, objects whose mesh cannot be read, and paint from versions that only knew colliders.
sealed class ColliderSurface : Surface
{
    public readonly Collider Collider;
    public ColliderSurface(Collider collider) : base(collider.transform) { Collider = collider; }

    public override bool Alive => Collider != null;

    protected override string Slot
    {
        get
        {
            var components = Transform.GetComponents<Collider>();
            for (int i = 0; i < components.Length; i++)
                if (components[i] == Collider) return i.ToString();
            return "0";
        }
    }

    public Hit From(RaycastHit h, Vector3 origin) =>
        new() { Surface = this, Point = h.point, Normal = h.normal, Distance = h.distance, Origin = origin };

    public override bool Raycast(Ray ray, float limit, out Hit hit)
    {
        hit = default;
        if (Collider == null || !Collider.Raycast(ray, out var h, limit)) return false;
        hit = From(h, ray.origin);
        return true;
    }

    public override bool Near(Vector3 point, float radius) => Collider.bounds.SqrDistance(point) <= radius * radius;
}

// The triangles a MeshRenderer draws.
sealed class ModelSurface : Surface
{
    public const string Suffix = "m";
    public readonly MeshRenderer Renderer;
    readonly Mesh mesh;
    readonly List<MeshReader.Part> parts;
    // A static batch is drawn from world-space vertices, so its renderer cannot move.
    readonly bool batched;
    // A tree the graphics card draws from a list of places. Its scene object is switched off and only holds the place,
    // and trunk and needles share one material, so the trunk is what lies this close to the axis.
    const float TrunkRadius = .35f, TrunkTop = 5;
    readonly bool trunk;
    Transform holder;
    Task<Shape> loading;
    Shape shape;
    public bool Unreadable { get; private set; }
    public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
    // Below this share of the screen height the game stops drawing the object. Zero without a LODGroup.
    public float CullHeight, CullSize;
    // Marks the last query that returned this surface.
    public int Visit;

    public ModelSurface(MeshRenderer renderer, Mesh mesh, List<MeshReader.Part> parts, bool batched, bool trunk = false) : base(renderer.transform)
    {
        this.trunk = trunk;
        Renderer = renderer;
        this.mesh = mesh;
        this.parts = parts;
        this.batched = batched;
    }

    protected override string Slot => Suffix;
    public override bool Alive => Renderer != null;
    public bool Pending => shape == null && !Unreadable;
    public bool Requested => loading != null || !Pending;
    public bool Drawn => trunk || Renderer.enabled && !Renderer.forceRenderingOff && Renderer.gameObject.activeInHierarchy;

    protected override bool Fixed => batched || trunk;

    public override Transform Holder
    {
        get
        {
            if (!trunk) return Transform;
            if (holder != null) return holder;
            holder = new GameObject("Drip tree").transform;
            holder.SetPositionAndRotation(Transform.position, Transform.rotation);
            holder.localScale = Transform.lossyScale;
            return holder;
        }
    }

    protected override void Moved()
    {
        if (trunk)
        {
            var foot = Transform.position;
            float wide = TrunkRadius * Scale.x;
            (MinX, MinY, MinZ) = (foot.x - wide, foot.y - Scale.y, foot.z - wide);
            (MaxX, MaxY, MaxZ) = (foot.x + wide, foot.y + TrunkTop * Scale.y, foot.z + wide);
            return;
        }
        var b = Renderer.bounds;
        Vector3 c = b.center, e = b.extents;
        MinX = c.x - e.x; MinY = c.y - e.y; MinZ = c.z - e.z;
        MaxX = c.x + e.x; MaxY = c.y + e.y; MaxZ = c.z + e.z;
    }

    public float GapSquared(Vector3 p)
    {
        float dx = Math.Max(Math.Max(MinX - p.x, p.x - MaxX), 0);
        float dy = Math.Max(Math.Max(MinY - p.y, p.y - MaxY), 0);
        float dz = Math.Max(Math.Max(MinZ - p.z, p.z - MaxZ), 0);
        return dx * dx + dy * dy + dz * dz;
    }

    public override bool Near(Vector3 point, float radius)
    {
        Sync();
        return GapSquared(point) <= radius * radius;
    }

    // Starts reading the mesh; the triangle tree is built on a worker thread.
    public void Request()
    {
        if (Requested) return;
        try { loading = MeshReader.Start(mesh, parts, batched ? new Affine(Transform.worldToLocalMatrix) : null, trunk ? TrunkRadius : 0); }
        catch (Exception e) { Fail(e.GetBaseException().Message); }
    }

    // Takes a finished tree over without waiting for one.
    public void Settle()
    {
        if (loading != null && loading.IsCompleted) Load();
    }

    public Shape Load()
    {
        if (shape != null || Unreadable) return shape;
        Request();
        if (Unreadable) return null;
        try
        {
            var read = loading.Result;
            Sync();
            if (read.Empty) Fail("no triangles");
            else if (!Contains(read)) Fail("triangles outside the drawn bounds");
            else shape = read;
        }
        catch (Exception e) { Fail(e.GetBaseException().Message); }
        loading = null;
        return shape;
    }

    void Fail(string reason)
    {
        Unreadable = true;
        MelonLogger.Warning($"Drip paints the collider of {Renderer.name} instead of its model: {reason}");
    }

    // The GPU data is raw memory, so a layout this code misreads must not become a surface.
    bool Contains(Shape read)
    {
        var center = ToWorld.Point((read.Min + read.Max) / 2);
        float slack = .1f + .05f * ((MaxX - MinX) + (MaxY - MinY) + (MaxZ - MinZ));
        return center.X > MinX - slack && center.X < MaxX + slack && center.Y > MinY - slack && center.Y < MaxY + slack &&
               center.Z > MinZ - slack && center.Z < MaxZ + slack;
    }

    public override bool Raycast(Ray ray, float limit, out Hit hit)
    {
        hit = default;
        if (Renderer == null) return false;
        Sync();
        Vector3 origin = ray.origin, direction = ray.direction;
        return Crosses(origin, direction, limit) && Trace(origin, direction, limit, out hit);
    }

    public bool Trace(Vector3 origin, Vector3 direction, float limit, out Hit hit)
    {
        hit = default;
        var target = Load();
        if (target == null) return false;
        // The local direction keeps its length, so distances along it stay world distances.
        if (!target.Raycast(ToLocal.Point(origin.N()), ToLocal.Vector(direction.N()), limit, out float distance, out var normal)) return false;
        hit = new Hit
        {
            Surface = this,
            Distance = distance,
            Origin = origin,
            Point = (origin.N() + direction.N() * distance).U(),
            Normal = N.Vector3.Normalize(ToLocal.Transposed(normal)).U()
        };
        return true;
    }

    public bool Crosses(Vector3 o, Vector3 d, float limit)
    {
        float near = 0, far = limit;
        return Slab(o.x, d.x, MinX, MaxX, ref near, ref far) && Slab(o.y, d.y, MinY, MaxY, ref near, ref far) &&
               Slab(o.z, d.z, MinZ, MaxZ, ref near, ref far);
    }

    static bool Slab(float o, float d, float min, float max, ref float near, ref float far)
    {
        min -= .002f; max += .002f;
        if (Math.Abs(d) < 1e-9f) return o >= min && o <= max;
        float a = (min - o) / d, b = (max - o) / d;
        near = Math.Max(near, Math.Min(a, b));
        far = Math.Min(far, Math.Max(a, b));
        return near <= far;
    }
}
