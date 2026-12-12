using UnityEngine;
using Object = UnityEngine.Object;

namespace Drip;

public sealed partial class Mod
{
    static readonly Color Mint = new(.17f, .91f, .77f);
    GameObject sponge, foam;
    bool wiping;
    ToolSound scrub;
    float sudsUntil, nextFoam;
    float compression;
    readonly List<Color32> picked = new();
    readonly List<Bubble> bubbles = new();
    Mesh foamMesh;
    struct Bubble
    {
        public Vector3 Position, Velocity;
        public float Life, Size;
        public Color Ink;
        public bool Flying;
    }

    void Wipe(RaycastHit h)
    {
        float distance = wiping ? Vector3.Distance(previous.point, h.point) : 0;
        bool same = wiping && previous.collider == h.collider && distance < .65f &&
                  Vector3.Dot(previous.normal, h.normal) > .75f;
        picked.Clear();
        if (same && distance < .006f && runs.Count == 0)
        {
            if (Time.time >= nextFoam) { paint.Dampen(h); Foam(h, 1); }
            return;
        }
        int steps = same ? Mathf.CeilToInt(distance / .04f) : 1;
        for (int i = 1; i < steps; i++)
        {
            var p = Vector3.Lerp(previous.point, h.point, (float)i / steps);
            if (h.collider.Raycast(new Ray(p + h.normal * .04f, -h.normal), out var mid, .08f))
                WipeAt(mid);
        }
        WipeAt(h);
        previous = h;
        wiping = true;
        if (picked.Count > 0) sudsUntil = Time.time + .14f;
        if (!same || Time.time >= nextFoam || steps > 2) Foam(h, steps);
    }

    void Foam(RaycastHit h, int steps)
    {
        bool clean = picked.Count == 0;
        nextFoam = Time.time + Mathf.Lerp(.145f, .032f, glide);
        var across = Vector3.Cross(h.normal, Mathf.Abs(h.normal.y) < .95f ? Vector3.up : Vector3.forward).normalized;
        var up = Vector3.Cross(across, h.normal);
        float Range(float extent) => (float)(random.NextDouble() * 2 - 1) * extent;
        int clusters = clean ? 2 : Mathf.Min(5, 2 + steps + picked.Count);
        for (int i = 0; i < clusters && bubbles.Count < 210; i++)
        {
            float angle = Range(Mathf.PI);
            var edge = across * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            var origin = h.point + edge * (.106f + Range(.012f));
            if (!h.collider.Raycast(new Ray(origin + h.normal * .05f, -h.normal), out var rim, .1f) ||
               Vector3.Dot(h.normal, rim.normal) < .65f) continue;
            Color pigment = clean ? new Color(.77f, .94f, 1) : picked[i % picked.Count];
            pigment.a = 1;
            for (int j = 0; j < 4; j++)
            {
                bool airborne = j == 0 && (glide > .25f || !clean);
                float size = j == 0 ? .015f + Range(.005f) : .006f + Range(.0038f);
                var tint = Color.Lerp(pigment, Color.white, j == 0 ? .08f : j == 1 ? .34f : .8f);
                tint.a = clean ? .8f : 1;
                bubbles.Add(new Bubble
                {
                    Position = rim.point + rim.normal * (size + .001f) + across * Range(.012f) + up * Range(.012f),
                    Velocity = airborne ? edge * Range(.12f) + rim.normal * .16f + Vector3.up * .12f :
                        Vector3.ProjectOnPlane(Vector3.down, rim.normal) * .018f,
                    Life = airborne ? .42f + Range(.09f) : .86f + Range(.26f),
                    Size = size,
                    Ink = tint,
                    Flying = airborne
                });
            }
        }
    }

    void WipeAt(RaycastHit h)
    {
        paint.Dampen(h);
        Dry(h);
        if (paint.Scrub(h, picked))
            runs.RemoveAll(r => r.Hit.collider == h.collider && (r.Hit.point - h.point).sqrMagnitude < Paint.WipeRadius * Paint.WipeRadius);
    }

    void CreateScrub()
    {
        using var reader = new BinaryReader(Asset("Scrub.wav"));
        // The generator writes mono PCM16 with a standard 44-byte WAV header.
        reader.BaseStream.Position = 40;
        var samples = new float[reader.ReadInt32() / 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16() / 32768f;
        var sound = AudioClip.Create("Drip wet sponge", samples.Length, 1, 22050, false);
        modelAssets.Add(sound);
        if (!sound.SetData(samples, 0))
        {
            LoggerInstance.Warning("Sponge sound data rejected, wiping silently");
            return;
        }
        scrub = new ToolSound(sponge, sound);
    }

    void UpdateSponge(Transform camera, bool pressed, RaycastHit hit, float dt)
    {
        if (sponge == null)
        {
            sponge = new GameObject("Drip Sponge");
            sponge.transform.SetParent(camera, false);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material Pad(Color color)
            {
                var m = new Material(shader) { color = color };
                m.SetFloat("_Smoothness", .09f);
                modelAssets.Add(m);
                return m;
            }
            var grip = Pad(Color.white);
            var pores = LoadImage("Foam.png");
            grip.mainTexture = pores;
            if (grip.HasProperty("_BaseMap")) grip.SetTexture("_BaseMap", pores);
            LoadTool("Sponge.mesh", sponge.transform, null, new[] { grip, Pad(new Color(.03f, .36f, .42f)), Pad(Mint), Pad(new Color(.17f, .05f, .24f)) });
            CreateScrub();
        }
        sponge.SetActive(true);
        PlacePad(camera, pressed, hit, dt);
    }

    readonly List<Vector3> corners = new();
    readonly List<Vector2> coords = new();
    readonly List<Color32> shades = new();
    readonly List<int> faces = new();
    void UpdateFoam(Transform camera, float dt)
    {
        if (bubbles.Count == 0) { if (foam != null && foam.activeSelf) foam.SetActive(false); return; }
        if (foam == null)
        {
            foam = new GameObject("Drip suds");
            foamMesh = new Mesh { name = "Drip suds" };
            foamMesh.MarkDynamic();
            foam.AddComponent<MeshFilter>().sharedMesh = foamMesh;
            var material = new Material(Shader.Find("Sprites/Default"));
            var tex = Texture(64, (x, y) =>
            {
                float r = new Vector2(x - .5f, y - .5f).magnitude * 2;
                float gleam = new Vector2(x - .34f, y - .69f).magnitude;
                float edge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, .92f, r));
                float highlight = Mathf.Clamp01(1 - gleam * 6);
                return new Color(1, 1, 1, Mathf.Clamp01((1 - r) * 14) * Mathf.Clamp01(.29f + edge * .65f + highlight * 1.6f));
            });
            material.mainTexture = tex;
            modelAssets.Add(tex); modelAssets.Add(material); modelAssets.Add(foamMesh);
            var renderer = foam.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 32766;
        }
        foam.SetActive(true);
        corners.Clear(); coords.Clear(); shades.Clear(); faces.Clear();
        var right = camera.right; var up = camera.up;
        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            var b = bubbles[i];
            b.Life -= dt;
            if (b.Life <= 0) { bubbles.RemoveAt(i); continue; }
            if (b.Flying) b.Velocity += Vector3.down * dt * 1.14f;
            b.Position += b.Velocity * dt;
            bubbles[i] = b;
            float fade = Mathf.Clamp01(b.Life * 6);
            var x = right * (b.Size * fade); var y = up * (b.Size * fade);
            int k = corners.Count;
            corners.Add(b.Position - x - y); corners.Add(b.Position - x + y);
            corners.Add(b.Position + x + y); corners.Add(b.Position + x - y);
            coords.Add(Vector2.zero); coords.Add(Vector2.up); coords.Add(Vector2.one); coords.Add(Vector2.right);
            var color = b.Ink; color.a *= fade;
            for (int j = 0; j < 4; j++) shades.Add(color);
            faces.Add(k); faces.Add(k + 1); faces.Add(k + 2);
            faces.Add(k); faces.Add(k + 2); faces.Add(k + 3);
        }
        foamMesh.Clear();
        if (corners.Count == 0) return;
        foamMesh.vertices = corners.ToArray();
        foamMesh.uv = coords.ToArray();
        foamMesh.colors32 = shades.ToArray();
        foamMesh.triangles = faces.ToArray();
        foamMesh.RecalculateBounds();
    }

    void ReleaseSponge()
    {
        ReleaseDrag();
        reach = glide = compression = pressSpeed = 0;
        lastSurface = null;
        bubbles.Clear();
        scrub = null;
        sudsUntil = 0;
        if (foam != null) Object.Destroy(foam);
        if (sponge != null) Object.Destroy(sponge);
        foam = sponge = null;
    }
}
