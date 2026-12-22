using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

struct Puff
{
    public Vector3 Position, Velocity;
    public float Life, Size;
    public Color Ink;
    public bool Falls;
    // Metres per second a cloud spreads. Zero makes a bubble, which shrinks away at the end instead.
    public float Growth;
    // Share of the speed lost per second, as an exponent.
    public float Drag;
}

// Small squares facing the camera, drawn as one mesh.
sealed class Puffs
{
    public readonly List<Puff> Items = new();
    readonly GameObject obj;
    readonly Mesh mesh;
    readonly bool lit;
    readonly List<Vector3> corners = new(), normals = new();
    readonly List<Vector2> coords = new();
    readonly List<Color32> shades = new();
    readonly List<int> faces = new();

    // A cone of spray from a nozzle, drawn for one frame.
    public (Vector3 from, Vector3 to, float width, Color ink)? Jet;

    // The caller owns the material.
    public Puffs(string name, Material material, bool lit)
    {
        this.lit = lit;
        obj = new GameObject(name);
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = 32766;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public void Update(Transform camera, float dt)
    {
        if (Items.Count == 0 && Jet == null) { if (obj.activeSelf) obj.SetActive(false); return; }
        if (!obj.activeSelf) obj.SetActive(true);
        corners.Clear(); normals.Clear(); coords.Clear(); shades.Clear(); faces.Clear();
        Vector3 right = camera.right, up = camera.up, toward = -camera.forward;
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            // Plain floats, because every Vector3 operation is a call into the game.
            var p = Items[i];
            p.Life -= dt;
            if (p.Life <= 0) { Items.RemoveAt(i); continue; }
            if (p.Falls) p.Velocity.y -= dt * 1.14f;
            float slow = p.Drag > 0 ? MathF.Exp(-p.Drag * dt) : 1;
            p.Velocity.x *= slow; p.Velocity.y *= slow; p.Velocity.z *= slow;
            p.Position.x += p.Velocity.x * dt; p.Position.y += p.Velocity.y * dt; p.Position.z += p.Velocity.z * dt;
            p.Size += p.Growth * dt;
            Items[i] = p;
            float fade = Math.Min(1, p.Life * 6);
            float size = p.Growth > 0 ? p.Size : p.Size * fade;
            int k = corners.Count;
            Corner(p.Position, -size, -size); Corner(p.Position, -size, size);
            Corner(p.Position, size, size); Corner(p.Position, size, -size);
            coords.Add(new Vector2()); coords.Add(new Vector2 { y = 1 }); coords.Add(new Vector2 { x = 1, y = 1 }); coords.Add(new Vector2 { x = 1 });
            var color = new Color32 { r = Level(p.Ink.r), g = Level(p.Ink.g), b = Level(p.Ink.b), a = Level(p.Ink.a * fade) };
            for (int j = 0; j < 4; j++) { shades.Add(color); if (lit) normals.Add(toward); }
            faces.Add(k); faces.Add(k + 1); faces.Add(k + 2);
            faces.Add(k); faces.Add(k + 2); faces.Add(k + 3);
        }
        if (Jet is { } jet) Cone(jet.from, jet.to, jet.width, jet.ink, toward);
        Jet = null;
        mesh.Clear();
        if (corners.Count == 0) return;
        mesh.vertices = corners.ToArray();
        if (lit) mesh.normals = normals.ToArray();
        mesh.uv = coords.ToArray();
        mesh.colors32 = shades.ToArray();
        mesh.triangles = faces.ToArray();
        mesh.RecalculateBounds();

        void Corner(Vector3 center, float x, float y) => corners.Add(new Vector3
        {
            x = center.x + right.x * x + up.x * y, y = center.y + right.y * x + up.y * y, z = center.z + right.z * x + up.z * y
        });
        static byte Level(float share) => (byte)Math.Clamp(share * 255, 0, 255);
    }

    // Thins out on its way, where the puffs take over.
    void Cone(Vector3 from, Vector3 to, float width, Color ink, Vector3 toward)
    {
        const int steps = 10;
        var side = Vector3.Cross(to - from, toward).normalized;
        int k = corners.Count;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            var center = Vector3.Lerp(from, to, t);
            var reach = side * Mathf.Lerp(.0025f, width, t);
            Color shade = ink;
            shade.a *= (1 - t) * (1 - t);
            corners.Add(center - reach); corners.Add(center); corners.Add(center + reach);
            for (int j = 0; j < 3; j++)
            {
                coords.Add(new Vector2(j * .5f, .5f));
                shades.Add(shade);
                if (lit) normals.Add(toward);
            }
            if (i == steps) break;
            for (int j = 0; j < 2; j++)
            {
                int a = k + i * 3 + j;
                faces.Add(a); faces.Add(a + 3); faces.Add(a + 4);
                faces.Add(a); faces.Add(a + 4); faces.Add(a + 1);
            }
        }
    }

    public void Dispose()
    {
        if (obj != null) Object.Destroy(obj);
        if (mesh != null) Object.Destroy(mesh);
    }
}
