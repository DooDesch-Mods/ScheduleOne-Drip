using DooDesch.Localization;
using UnityEngine;
using Il2CppScheduleOne.PlayerScripts;
using Object = UnityEngine.Object;

namespace Drip;

public sealed partial class Mod
{
    GameObject can;
    Transform nozzle;
    ToolSound hiss;
    Material accent;
    Texture2D spectrum, mix, ring;
    PlayerCamera picker;
    float preview, lastHue = -1, noticeUntil;
    string notice;
    int drag;
    bool confirmDelete;
    float startedUntil;

    void Notice(string text) { notice = text; noticeUntil = Time.unscaledTime + 2; }
    void ClosePicker()
    {
        if (picker == null) return;
        if (picker.activeUIElements.Count == 0) { picker.LockMouse(); picker.SetCanLook(true); }
        picker = null;
        drag = 0;
        confirmDelete = false;
        startedUntil = 0;
    }

    static Texture2D Texture(int size, Func<float, float, Color> sample)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) tex.SetPixel(x, y, sample(x / (size - 1f), y / (size - 1f)));
        tex.Apply();
        return tex;
    }

    readonly List<Object> modelAssets = new();
    static Stream Asset(string name) => typeof(Mod).Assembly.GetManifestResourceStream("Drip.Art." + name)
        ?? throw new FileNotFoundException(name);

    Texture2D LoadImage(string name)
    {
        using var file = Asset(name);
        using var data = new MemoryStream();
        file.CopyTo(data);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        modelAssets.Add(tex);
        if (!ImageConversion.LoadImage(tex, (Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)data.ToArray(), false))
            throw new InvalidDataException(name);
        tex.anisoLevel = 4;
        return tex;
    }

    Sprite Icon(string file)
    {
        var tex = LoadImage(file);
        var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f));
        modelAssets.Add(sprite);
        return sprite;
    }

    void LoadTool(string file, Transform root, Transform moving, Material[] materials)
    {
        using var reader = new BinaryReader(Asset(file));
        int parts = reader.ReadInt32();
        for (int i = 0; i < parts; i++)
        {
            var part = new GameObject(reader.ReadString()) { layer = 2 };
            int material = reader.ReadByte();
            part.transform.SetParent(reader.ReadBoolean() ? moving : root, false);
            int count = reader.ReadInt32();
            var triangles = new int[reader.ReadInt32()];
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int j = 0; j < count; j++)
            {
                vertices[j] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[j] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[j] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            for (int j = 0; j < triangles.Length; j++) triangles[j] = reader.ReadInt32();
            var mesh = new Mesh { name = part.name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            modelAssets.Add(mesh);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials[material];
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void CreateCan(Transform camera)
    {
        can = new GameObject("Drip");
        can.transform.SetParent(camera, false);
        nozzle = new GameObject("Button").transform;
        nozzle.SetParent(can.transform, false);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material Lacquer(Color color, float gloss, float metal = 0)
        {
            var mat = new Material(shader) { color = color };
            modelAssets.Add(mat);
            mat.SetFloat("_Smoothness", gloss);
            mat.SetFloat("_Metallic", metal);
            return mat;
        }
        accent = Lacquer(Ink, .49f);
        var wrap = Lacquer(Color.white, .28f);
        var texture = LoadImage("Wrap.png");
        wrap.mainTexture = texture;
        if (wrap.HasProperty("_BaseMap")) wrap.SetTexture("_BaseMap", texture);
        var materials = new[]{wrap,Lacquer(new Color(.82f,.85f,.94f),.65f,.58f),
            Lacquer(new Color(.14f,.10f,.24f),.5f),accent,Lacquer(new Color(1,.95f,.8f),.33f)};
        LoadTool("Drip.mesh", can.transform, nozzle, materials);
        CreateSounds();
    }

    void ReleaseCan()
    {
        ReleaseSponge();
        ReleaseFeel();
        foreach (var asset in modelAssets) if (asset != null) Object.Destroy(asset);
        modelAssets.Clear();
        foreach (Object o in new Object[] { can, mix, ring, spectrum })
            if (o != null) Object.Destroy(o);
        can = null;
        lastHue = -1;
    }

    void UpdateCan(Transform camera, bool down, float dt)
    {
        bool drawn = can == null;
        if (drawn) CreateCan(camera);
        if (!can.activeSelf) { can.SetActive(true); drawn = true; }
        if (drawn) Shake();
        accent.color = Ink;
        MoveCan(down, dt);
        SoundCan(down, dt);
    }

    GUIStyle fill;
    void Fill(Rect rect, Color color, Texture2D texture = null)
    {
        fill ??= new GUIStyle();
        fill.normal.background = texture ?? Texture2D.whiteTexture;
        fill.hover.background = fill.normal.background;
        GUI.color = color;
        GUI.Box(rect, "", fill);
        GUI.color = Color.white;
    }

    public override void OnGUI()
    {
        if (!main || failed || Event.current.type != EventType.Repaint) return;
        var saved = GUI.color;
        try { DrawTools(); }
        catch (Exception ex)
        {
            failed = true;
            LoggerInstance.Error("Drip palette failed: " + ex);
            ClosePicker();
            ReleaseCan();
        }
        finally { GUI.color = saved; }
    }

    void DrawTools()
    {
        float cx = Screen.width * .5f, cy = Screen.height * .5f;
        if (noticeUntil > Time.unscaledTime) GUI.Box(new Rect(cx - 90, cy + 60, 180, 28), notice);
        if (!held) return;
        if (ring == null) ring = Texture(128, (x, y) => new Color(1, 1, 1,
            Mathf.Clamp01(2 - Mathf.Abs(new Vector2(x - .5f, y - .5f).magnitude - .47f) * 128)));
        if (picker == null)
        {
            if (dragCamera != null && !wiping)
            {
                float focal = cy / Mathf.Tan(dragCamera.Camera.fieldOfView * Mathf.Deg2Rad * .5f);
                Fill(new Rect(cx + contact.x * focal - 7, cy - contact.y * focal - 7, 14, 14), Color.white, ring);
            }
            if (preview > 0 && dragCamera == null)
            {
                float r = Mathf.Clamp(preview, 8, 180);
                var color = spongeHeld ? Mint : Ink;
                color.a = spraying || wiping ? .3f : .86f;
                Fill(new Rect(cx - r, cy - r, r * 2, r * 2), color, ring);
            }
            return;
        }
        if (spectrum == null) spectrum = Texture(128, (x, y) => Color.HSVToRGB(1 - y, 1, 1));
        float left = cx - 150, top = cy - 232;
        Fill(new Rect(left - 16, top - 16, 332, 464), new Color(.045f, .05f, .07f, .97f));
        GUI.Label(new Rect(left, top, 230, 25), "DRIP     /     " + L10n.T(caps[cap]));
        Fill(new Rect(left + 242, top, 58, 20), Ink);
        var square = new Rect(left, top + 34, 258, 198);
        var hues = new Rect(left + 270, top + 34, 30, 198);
        var flow = new Rect(left, top + 288, 300, 22);
        Vector2 mouse = Event.current.mousePosition;
        bool click = Input.GetMouseButton(0);
#if DEBUG
        if(controls && phase==2) { mouse = hues.center; click = true; }
#endif
        var choices = new[]
        {
            new Rect(left, top + 364, 147, 29), new Rect(left + 153, top + 364, 147, 29),
            new Rect(left, top + 403, 147, 29), new Rect(left + 153, top + 403, 147, 29)
        };
#if DEBUG
        CheckMouse(choices, i => RecentSlot(left, top + 246, i), ref mouse, ref click);
#endif
        bool pressed = click && drag == 0;
        if (!click) drag = 0;
        else if (drag == 0) drag = square.Contains(mouse) ? 1 : hues.Contains(mouse) ? 2 : flow.Contains(mouse) ? 3 : 4;
        if (drag == 1)
        {
            saturation = Mathf.Clamp01((mouse.x - left) / square.width);
            value = 1 - Mathf.Clamp01((mouse.y - square.y) / square.height);
        }
        if (drag == 2) hue = Mathf.Clamp01((mouse.y - hues.y) / hues.height);
        RecentColors(left, top + 246, mouse, pressed);
        if (drag == 3) pressure = Mathf.Clamp((mouse.x - left) / 300, .08f, 1);
        if (lastHue != hue)
        {
            if (mix != null) Object.Destroy(mix);
            mix = Texture(48, (x, y) => Color.HSVToRGB(hue, x, y));
            lastHue = hue;
        }
        Fill(square, Color.white, mix);
        Fill(hues, Color.white, spectrum);
        Fill(new Rect(left + saturation * 258 - 8, square.y + (1 - value) * 198 - 8, 16, 16), value > .65f ? Color.black : Color.white, ring);
        Fill(new Rect(hues.x - 3, hues.y + 198 * hue - 2, 36, 4), Color.white);
        Fill(flow, new Color(.18f, .19f, .22f));
        Fill(new Rect(left, flow.y, 300 * pressure, 22), Ink);
        GUI.Box(flow, L10n.T("Flow   {0}%", Mathf.RoundToInt(pressure * 100)));
        for (int i = 0; i < 3; i++)
        {
            var button = new Rect(left + 102 * i, top + 325, 96, 29);
            if (drag == 4 && button.Contains(mouse)) cap = i;
            GUI.Box(button, L10n.T(caps[i]));
            if (cap == i) Fill(new Rect(button.x, button.yMax, 96, 3), Ink);
        }
        for (int i = 0; i < 2; i++)
        {
            var button = choices[i];
            if (pressed && button.Contains(mouse)) glow = i == 1;
            GUI.Box(button, L10n.T(i == 0 ? "Normal paint" : "Glow paint"));
            if (glow == (i == 1)) Fill(new Rect(button.x, button.yMax, 147, 3), Ink);
        }
        PieceButtons(choices[2], choices[3], mouse, pressed);
    }

    List<Paint.Shade> recent = new();
    static Rect RecentSlot(float left, float top, int i) => new(left + i * 38, top, 34, 28);

    // The colors sprayed last. Glow paint has a ring in its field.
    void RecentColors(float left, float top, Vector2 mouse, bool pressed)
    {
        for (int i = 0; i < Paint.RecentCount; i++)
        {
            var slot = RecentSlot(left, top, i);
            if (i >= recent.Count) { Fill(slot, new Color(.1f, .11f, .14f)); continue; }
            var shade = recent[i];
            if (pressed && slot.Contains(mouse))
            {
                Color.RGBToHSV(shade.Color, out hue, out saturation, out value);
                glow = shade.Glow;
            }
            Fill(slot, shade.Color);
            if (shade.Glow) Fill(new Rect(slot.center.x - 8, slot.center.y - 8, 16, 16), shade.Color.grayscale > .6f ? Color.black : Color.white, ring);
            if (new Paint.Shade(Ink, Look) == shade) Fill(new Rect(slot.x, slot.yMax + 2, slot.width, 3), Color.white);
        }
    }

    void PieceButtons(Rect start, Rect delete, Vector2 mouse, bool pressed)
    {
        bool any = paint != null && paint.HasPiece;
        if (!any) confirmDelete = false;
        if (pressed)
        {
            bool confirmed = confirmDelete && delete.Contains(mouse);
            confirmDelete = !confirmDelete && any && delete.Contains(mouse);
            if (confirmed)
            {
                // A drip still running belongs to a stroke that is about to go.
                runs.Clear();
                wetPaint.Clear();
                LoggerInstance.Msg($"Deleted the current piece, {paint.DeletePiece()} strokes");
            }
            if (any && start.Contains(mouse))
            {
                paint.NewPiece();
                startedUntil = Time.unscaledTime + 1.6f;
            }
        }
        // Both buttons act on the current piece, so they fade while it is empty.
        GUI.color = any || startedUntil > Time.unscaledTime ? Color.white : new Color(1, 1, 1, .4f);
        GUI.Box(start, L10n.T(startedUntil > Time.unscaledTime ? "New piece started" : "New piece"));
        GUI.color = any ? Color.white : new Color(1, 1, 1, .4f);
        if (confirmDelete) Fill(delete, new Color(.72f, .12f, .14f));
        GUI.Box(delete, L10n.T(confirmDelete ? "Click again to delete" : "Delete piece"));
        GUI.color = Color.white;
    }
}
