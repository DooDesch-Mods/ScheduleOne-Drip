#if DEBUG
using System.Collections;
using System.Diagnostics;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace Drip;

// dripcheck <name>: sprays like a player would, with the ray and the mouse button supplied by the check, and logs
// PASS or FAIL. Stand in front of something paintable first. Names are listed in CheckCommand.
public sealed partial class Mod
{
    bool autoHold, autoPress, autoPalette;
    int BubbleCount => suds?.Items.Count ?? 0;
    string autoClick;
    Vector2 autoAim;
    object checking;

    void CheckCommand(string[] parts)
    {
        string name = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
        if (name == "click") { autoClick = parts.Length > 2 ? parts[2].ToLowerInvariant() : ""; return; }
        IEnumerator run = name switch
        {
            "aim" => CheckAim(),
            "looks" => CheckLooks(),
            "cover" => CheckCover(),
            "passes" => CheckPasses(),
            "undo" => CheckUndo(),
            "piece" => CheckPiece(),
            "reload" => CheckReload(),
            "old" => CheckOld(),
            "wipe" => CheckWipe(),
            "speed" => CheckSpeed(),
            "juice" => CheckJuice(),
            "burst" => CheckBurst(parts.Skip(2).Select(p => float.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray()),
            "materials" => CheckMaterials(parts.Length > 2 ? parts[2] : ""),
            "menu" => CheckMenu(parts.Length > 2 ? parts[2] : "on"),
            "clear" => CheckClear(),
            "digest" => CheckDigest(),
            "rejoin" => CheckRejoin(),
            "heart" => DrawHeart(parts.Skip(2).Select(p => float.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray()),
            "wet" => CheckWet(),
            "recent" => CheckRecent(),
            _ => null
        };
        if (run == null)
        {
            MelonLogger.Msg("[Check] names: aim looks cover passes undo piece reload old wipe speed juice burst [pitch] [hue] [glow] heart [size yaw pitch cap hue saturation value glow seconds] wet recent clear digest rejoin materials [name] menu [on|off] click [normal|glow|new|delete|1-8]");
            return;
        }
        if (checking != null) MelonCoroutines.Stop(checking);
        checking = MelonCoroutines.Start(Guard(name, run));
    }

    IEnumerator Guard(string name, IEnumerator run)
    {
        while (true)
        {
            object step;
            try
            {
                if (failed) throw new InvalidOperationException("Drip stopped, see the error above");
                if (!run.MoveNext()) break;
                step = run.Current;
            }
            catch (Exception e)
            {
                MelonLogger.Error($"[Check] FAIL {name}: {e}");
                break;
            }
            yield return step;
        }
        autoPress = false;
        if (name != "menu") autoHold = false;
        checking = null;
        MelonLogger.Msg("[Check] done " + name);
    }

    static void Verdict(bool ok, string text) => MelonLogger.Msg($"[Check] {(ok ? "PASS" : "FAIL")} {text}");

    // Overrides what the player's hands do while a check runs.
    void CheckInput(Camera camera, ref bool focus, ref bool palette, ref bool primary, ref Ray ray)
    {
        if (!autoHold) return;
        focus = true;
        palette = autoPalette;
        primary = autoPress;
        ray = AutoRay(camera, autoAim);
    }

    static Ray AutoRay(Camera camera, Vector2 aim) => new(camera.transform.position,
        camera.transform.TransformDirection(Quaternion.Euler(aim.y, aim.x, 0) * Vector3.forward));

    static Camera View => PlayerSingleton<PlayerCamera>.Instance.Camera;

    // Waits until the can is held and every model in reach is read.
    IEnumerator Ready(string item = CanId)
    {
        autoHold = true;
        autoPress = autoPalette = false;
        autoAim = Vector2.zero;
        Give(PlayerSingleton<PlayerInventory>.Instance, item);
        float limit = Time.time + 20;
        yield return null;
        yield return null;
        while (!(held && Surfaces.Settled) && Time.time < limit) yield return null;
        if (!held || !Surfaces.Settled) throw new Exception($"not ready: held {held}, {Surfaces.Status}");
        runs.Clear();
        wetPaint.Clear();
    }

    IEnumerator Stroke(Vector2 from, Vector2 to, float seconds)
    {
        for (float t = 0; t < 1; t += Time.deltaTime / seconds)
        {
            autoAim = Vector2.Lerp(from, to, t);
            autoPress = true;
            yield return null;
        }
        autoAim = to;
        yield return null;
    }

    IEnumerator Release()
    {
        autoPress = false;
        yield return null;
        yield return null;
    }

    IEnumerator CheckClear()
    {
        yield return Release();
        Stop();
        runs.Clear();
        wetPaint.Clear();
        MelonLogger.Msg($"[Check] removed {paint.Clear()} strokes");
    }

    // The same line on every player's machine means the same paint.
    IEnumerator CheckDigest()
    {
        MelonLogger.Msg($"[Check] digest {paint.Count} strokes, {paint.SampleDigest()}");
        yield break;
    }

    // Throws this client's paint away and asks the host for all of it again, like a player who joins late.
    IEnumerator CheckRejoin()
    {
        if (NativeBus.IsHost) throw new Exception("only a client can join again");
        int count = paint.Count;
        paint.Dispose();
        paint = new Paint(null);
        float limit = Time.time + 20;
        while (paint.Count < count && Time.time < limit) yield return null;
        Verdict(paint.Count == count, $"joined again, strokes {count} -> {paint.Count}");
        Verdict(paint.WetCount == 0, $"paint from before is dry, {paint.WetCount} wet marks");
    }

    // Right after another player sprayed.
    IEnumerator CheckWet()
    {
        Verdict(paint.WetCount > 0, $"{paint.WetCount} wet marks from the other player");
        yield break;
    }

    IEnumerator CheckAim()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        var names = new Dictionary<string, int>();
        int model = 0, box = 0, missed = 0;
        var watch = Stopwatch.StartNew();
        for (float pitch = -20; pitch <= 30; pitch += 5)
            for (float yaw = -30; yaw <= 30; yaw += 1)
            {
                if (!Targets.Aim(AutoRay(View, new Vector2(yaw, pitch)), out var h)) { missed++; continue; }
                if (h.Surface is ModelSurface) model++; else box++;
                string name = (h.Surface is ModelSurface ? "" : "collider ") + h.Surface.Transform.name;
                names[name] = names.GetValueOrDefault(name) + 1;
            }
        double ms = watch.Elapsed.TotalMilliseconds / (model + box + missed);
        Verdict(model > 0, $"aim model={model} collider={box} missed={missed} {ms:F3} ms per ray, {Surfaces.Status}");
        MelonLogger.Msg("[Check] hit " + string.Join(", ", names.OrderByDescending(n => n.Value).Take(12).Select(n => $"{n.Key} {n.Value}")));
        Verdict(Targets.Aim(AutoRay(View, Vector2.zero), out var ahead), "ahead " + (ahead.Surface == null ? "nothing" : $"{ahead.Surface.Key} at {ahead.Distance:F2} m"));
    }

    IEnumerator CheckLooks()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        var (oldCap, oldGlow, oldHue) = (cap, glow, hue);
        float pitch = -12;
        foreach (var (c, g, h) in new[] { (1, false, .33f), (1, true, .33f), (0, false, .1f), (0, true, .1f), (2, false, .85f) })
        {
            cap = c; glow = g; hue = h;
            int before = paint.Count;
            var sweep = Stroke(new Vector2(-14, pitch), new Vector2(14, pitch), 1.2f);
            while (sweep.MoveNext()) yield return sweep.Current;
            autoPress = false;
            yield return null;
            yield return null;
            Verdict(paint.Count == before + 1, $"look cap={caps[c]} glow={g} strokes +{paint.Count - before}");
            pitch += c == 0 ? 3 : 6;
        }
        (cap, glow, hue) = (oldCap, oldGlow, oldHue);
    }

    // One stroke back and forth over everything ahead, to look at how it wraps around the object.
    IEnumerator CheckCover()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        cap = 1;
        int before = paint.Count, side = 1;
        for (float pitch = -20; pitch <= 25; pitch += 5, side = -side)
        {
            var sweep = Stroke(new Vector2(-28 * side, pitch), new Vector2(28 * side, pitch), 1);
            while (sweep.MoveNext()) yield return sweep.Current;
        }
        autoPress = false;
        yield return null;
        yield return null;
        Verdict(paint.Count == before + 1, $"cover {paint.MarkCount} marks on {paint.SurfaceCount} surfaces");
    }

    // Four quick passes start a drip, three do not, and a dry spot counts from the start.
    IEnumerator CheckPasses()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        cap = 1;
        int first = 0, side = 1;
        for (int pass = 1; pass <= 6 && first == 0; pass++, side = -side)
        {
            var sweep = Stroke(new Vector2(-7 * side, 0), new Vector2(7 * side, 0), .3f);
            while (sweep.MoveNext()) yield return sweep.Current;
            if (runs.Count > 0) first = pass;
        }
        Verdict(first is 4 or 5, $"first drip in pass {first}");
        autoPress = false;
        float until = Time.time + 8.5f;
        while (Time.time < until) yield return null;
        Verdict(runs.Count == 0, $"drips stopped, {runs.Count} left");
        side = 1;
        for (int pass = 1; pass <= 3; pass++, side = -side)
        {
            var sweep = Stroke(new Vector2(-7 * side, 0), new Vector2(7 * side, 0), .3f);
            while (sweep.MoveNext()) yield return sweep.Current;
        }
        Verdict(runs.Count == 0, $"three passes on dry paint, {runs.Count} drips");
        autoPress = false;
        yield return null;
    }

    // One mouse press that leaves the object and comes back is one undo step.
    IEnumerator CheckUndo()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        int before = paint.Count, pigment = paint.Pigment, pauses = 0;
        bool painting = false;
        for (float t = 0; t < 1; t += Time.deltaTime / 2)
        {
            // Straight up is sky or out of reach.
            autoAim = new Vector2(Mathf.Sin(t * 20) * 6, t is > .3f and < .5f ? -89 : 0);
            autoPress = true;
            yield return null;
            if (painting && !spraying) pauses++;
            painting = spraying;
        }
        autoPress = false;
        yield return null;
        yield return null;
        Verdict(paint.Count == before + 1 && pauses > 0, $"one press with {pauses} gaps made {paint.Count - before} strokes");
        int painted = paint.Pigment;
        TakeBack(false);
        Verdict(paint.Count == before && paint.Pigment == pigment, $"undo pigment {painted} -> {paint.Pigment}, before {pigment}");
        TakeBack(true);
        Verdict(paint.Count == before + 1 && paint.Pigment == painted, $"redo pigment {paint.Pigment}");
        TakeBack(false);
    }

    IEnumerator Bar(float pitch)
    {
        var sweep = Stroke(new Vector2(-6, pitch), new Vector2(6, pitch), .4f);
        while (sweep.MoveNext()) yield return sweep.Current;
        autoPress = false;
        yield return null;
        yield return null;
    }

    IEnumerator CheckPiece()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        paint.NewPiece();
        int start = paint.Count;
        foreach (float pitch in new[] { -4f, 0f })
        {
            var bar = Bar(pitch);
            while (bar.MoveNext()) yield return bar.Current;
        }
        int first = paint.Count, pigment = paint.Pigment;
        paint.NewPiece();
        TakeBack(false);
        Verdict(first == start + 2 && paint.Count == first, $"undo stops at the start of a piece, {paint.Count - start} strokes");
        foreach (float pitch in new[] { 4f, 8f, 12f })
        {
            var bar = Bar(pitch);
            while (bar.MoveNext()) yield return bar.Current;
        }
        int second = paint.Count - first, gone = paint.DeletePiece();
        Verdict(second == 3 && gone == 3 && paint.Count == first && paint.Pigment == pigment,
            $"delete removed {gone} of {second} strokes, pigment {paint.Pigment} of {pigment}");
        Verdict(!paint.HasPiece, "nothing left to delete");
    }

    IEnumerator CheckReload()
    {
        paint.End();
        paint.Flush();
        int count = paint.Count, pigment = paint.Pigment;
        paint.Save();
        string folder = Path.GetDirectoryName(paint.FilePath);
        yield return null;
        paint.Dispose();
        var watch = Stopwatch.StartNew();
        paint = new Paint(folder);
        double ms = watch.Elapsed.TotalMilliseconds;
        Verdict(paint.Count == count && paint.Pigment == pigment, $"reload strokes {count} -> {paint.Count}, pigment {pigment} -> {paint.Pigment}, {ms:F0} ms");
        TakeBack(false);
        Verdict(paint.Count == count, "undo leaves loaded paint alone");
    }

    // Loads a file as version 1.1.1 wrote it, with paint on a collider.
    IEnumerator CheckOld()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        Collider collider = null;
        RaycastHit hit = default;
        foreach (var h in Physics.RaycastAll(AutoRay(View, Vector2.zero), 3.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (Targets.Visible(h.collider, h.point, false) && (collider == null || h.distance < hit.distance)) { hit = h; collider = h.collider; }
        if (collider == null) throw new Exception("no collider with a visible model ahead");
        var surface = Surfaces.Get(collider);
        string folder = Path.Combine(Path.GetTempPath(), "DripOld");
        Directory.CreateDirectory(folder);
        using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "Drip.bin"))))
        {
            var t = surface.Transform;
            Vector3 p = t.InverseTransformPoint(hit.point), n = t.InverseTransformDirection(hit.normal);
            w.Write("Drip3"); w.Write(1); w.Write(surface.Key); w.Write(1);
            w.Write(NativeBus.LocalPlayerId); w.Write(1); w.Write(0);
            w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(n.x); w.Write(n.y); w.Write(n.z);
            w.Write(.09f); w.Write((byte)255); w.Write((byte)0); w.Write((byte)255); w.Write((byte)255);
        }
        string current = Path.GetDirectoryName(paint.FilePath);
        paint.End();
        paint.Save();
        paint.Dispose();
        paint = new Paint(folder);
        int pigment = paint.Pigment;
        Verdict(paint.Count == 1 && pigment > 0 && paint.LooksOf(0) == Paint.Look.Glow, $"old file {paint.Count} stroke, pigment {pigment}, look {paint.LooksOf(0)}, on {surface.Key}");
        if (Targets.Aim(AutoRay(View, Vector2.zero), out var model))
        {
            float gap = Vector3.Distance(model.Point, hit.point);
            paint.Scrub(model, picked);
            paint.End();
            Verdict(paint.Pigment < pigment, $"sponge on {(model.Surface is ModelSurface ? "the model" : "a collider")} {gap * 100:F1} cm from the old paint, pigment {pigment} -> {paint.Pigment}");
        }
        yield return null;
        paint.Dispose();
        paint = new Paint(current);
    }

    IEnumerator CheckWipe()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        paint.NewPiece();
        int before = paint.Pigment;
        for (float yaw = -6; yaw <= 6; yaw += 1)
            if (Targets.Aim(AutoRay(View, new Vector2(yaw, 0)), out var h)) paint.Dab(h, .05f, Color.red);
        paint.End();
        int painted = paint.Pigment;
        for (float yaw = -10; yaw <= 10; yaw += .5f)
            for (float pitch = -4; pitch <= 4; pitch += 2)
                if (Targets.Aim(AutoRay(View, new Vector2(yaw, pitch)), out var h)) paint.Scrub(h, picked);
        paint.End();
        paint.Flush();
        int left = paint.Pigment;
        Verdict(painted > before && left <= before, $"sponge pigment {before} -> {painted} -> {left}");
        TakeBack(false);
        Verdict(paint.Pigment == painted, $"undo sponge {paint.Pigment}");
        TakeBack(false);
    }

    int MistCount => (mist?.Items.Count ?? 0) + (neon?.Items.Count ?? 0);

    IEnumerator Pass(float seconds)
    {
        for (float end = Time.time + seconds; Time.time < end;) yield return null;
    }

    // What the can does besides painting: shaking, kick, mist, specks and the shine of fresh paint.
    IEnumerator CheckJuice()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        var (oldCap, oldHue, oldGlow) = (cap, hue, glow);
        (cap, glow) = (1, false);
        var wait = Pass(1);
        while (wait.MoveNext()) yield return wait.Current;
        int before = knocks;
        hue = Mathf.Repeat(hue + .4f, 1);
        wait = Pass(1);
        while (wait.MoveNext()) yield return wait.Current;
        Verdict(knocks - before is >= 5 and <= 8, $"new color shakes the can, {knocks - before} knocks");
        Verdict(MistCount == 0 && paint.WetCount == 0, $"at rest {MistCount} mist, {paint.WetCount} wet marks");

        int strokes = paint.Count, marks = specks, pigment = paint.Pigment, most = 0;
        float back = 0;
        for (float start = Time.time; Time.time < start + 2;)
        {
            autoAim = new Vector2(Mathf.Sin((Time.time - start) * 3) * 8, -4);
            autoPress = true;
            yield return null;
            back = Mathf.Min(back, kick);
            most = Math.Max(most, MistCount);
        }
        Verdict(back is < -.003f and > -.03f, $"kick {back * 1000:F1} mm");
        Verdict(most is > 20 and <= 200, $"up to {most} mist");
        Verdict(specks - marks > 5, $"{specks - marks} specks");
        Verdict(hiss.Source.isPlaying && hiss.Source.clip == mists[cap], $"hiss {hiss.Source.clip.name} at {hiss.Source.volume:F3}");
        Verdict(paint.CanBeWet, "the wet paint shader is loaded");
        Verdict(paint.WetCount > 5, $"{paint.WetCount} wet marks");
        autoPress = false;
        wait = Pass(1.2f);
        while (wait.MoveNext()) yield return wait.Current;
        Verdict(MistCount == 0 && !hiss.Source.isPlaying, $"after release {MistCount} mist, hiss {hiss.Source.isPlaying}");
        wait = Pass(7);
        while (wait.MoveNext()) yield return wait.Current;
        Verdict(paint.WetCount == 0, $"dry after 8 s, {paint.WetCount} wet marks");
        Verdict(paint.Count == strokes + 1, $"one stroke with its specks, {paint.Count - strokes}");
        TakeBack(false);
        Verdict(paint.Pigment == pigment, $"undo takes the specks too, pigment {paint.Pigment} of {pigment}");
        (cap, hue, glow) = (oldCap, oldHue, oldGlow);
    }

    // Sprays nine colors, takes an older one back in the menu and reads the list again after loading.
    IEnumerator CheckRecent()
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        var old = (cap, hue, saturation, value, glow);
        (cap, saturation, value) = (1, .8f, .9f);
        var sprayed = new List<Paint.Shade>();
        for (int i = 0; i < 9; i++)
        {
            (hue, glow) = (i / 9f, i % 3 == 1);
            var stroke = Stroke(new Vector2(-8 + i * 2, -4), new Vector2(-8 + i * 2, 0), .15f);
            while (stroke.MoveNext()) yield return stroke.Current;
            var release = Release();
            while (release.MoveNext()) yield return release.Current;
            sprayed.Insert(0, new Paint.Shade(Ink, Look));
        }
        sprayed.RemoveAt(8);
        Verdict(paint.Recent().SequenceEqual(sprayed), $"{paint.Recent().Count} colors, newest first");
        autoPalette = true;
        yield return null;
        yield return null;
        autoClick = "5";
        for (float limit = Time.time + 2; autoClick != null && Time.time < limit;) yield return null;
        yield return null;
        Verdict(new Paint.Shade(Ink, Look) == sprayed[4], $"click brings {sprayed[4]} back, now {new Paint.Shade(Ink, Look)}");
        autoPalette = false;
        yield return null;
        yield return null;
        var again = Stroke(new Vector2(-8, 4), new Vector2(8, 4), .3f);
        while (again.MoveNext()) yield return again.Current;
        var stop = Release();
        while (stop.MoveNext()) yield return stop.Current;
        var picked = sprayed[4];
        sprayed.RemoveAt(4);
        sprayed.Insert(0, picked);
        Verdict(paint.Recent().SequenceEqual(sprayed), "sprayed again, it moves to the front once");
        paint.Flush();
        paint.Save();
        string folder = Path.GetDirectoryName(paint.FilePath);
        paint.Dispose();
        paint = new Paint(folder);
        Verdict(paint.Recent().SequenceEqual(sprayed), $"{paint.Recent().Count} colors after loading");
        (cap, hue, saturation, value, glow) = old;
    }

    // Sprays a heart for pictures. Size, yaw and pitch are degrees seen from the player.
    IEnumerator DrawHeart(float[] o)
    {
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        (cap, hue, saturation, value, glow) = ((int)o[3], o[4], o[5], o[6], o[7] > 0);
        for (float t = 0; t < 1; t += Time.deltaTime / o[8])
        {
            float a = t * Mathf.PI * 2, sin = Mathf.Sin(a);
            float up = 13 * Mathf.Cos(a) - 5 * Mathf.Cos(2 * a) - 2 * Mathf.Cos(3 * a) - Mathf.Cos(4 * a);
            autoAim = new Vector2(o[1] + sin * sin * sin * o[0], o[2] - up / 16 * o[0]);
            autoPress = true;
            yield return null;
        }
        var release = Release();
        while (release.MoveNext()) yield return release.Current;
    }

    // Keeps spraying for ten seconds, long enough to take a picture of it.
    IEnumerator CheckBurst(float[] options)
    {
        float pitch = options.Length > 0 ? options[0] : -6;
        if (options.Length > 1) hue = options[1];
        glow = options.Length > 2 && options[2] > 0;
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        MelonLogger.Msg("[Check] spraying");
        for (float start = Time.time; Time.time < start + 10;)
        {
            float t = Time.time - start;
            autoAim = new Vector2(Mathf.Sin(t * 2) * 12, pitch + t);
            autoPress = true;
            yield return null;
        }
    }

    IEnumerator CheckSpeed()
    {
        Surfaces.GatherMs = Surfaces.ReadMs = 0;
        ticks.Clear();
        var ready = Ready();
        var frames = new List<float>();
        while (ready.MoveNext()) { frames.Add(Time.unscaledDeltaTime); yield return ready.Current; }
        Report("equip", frames);
        Report("equip, Drip alone", ticks);
        frames.Clear();
        ticks.Clear();
        for (float end = Time.time + 4; Time.time < end;) { yield return null; frames.Add(Time.unscaledDeltaTime); }
        Report("idle", frames);
        float idle = Report("idle, Drip alone", ticks);
        frames.Clear();
        ticks.Clear();
        cap = 1;
        float start = Time.time;
        while (Time.time < start + 6)
        {
            float t = Time.time - start;
            autoAim = new Vector2(12 * Mathf.Sin(t * 5), 6 * Mathf.Sin(t * 1.7f));
            autoPress = true;
            yield return null;
            frames.Add(Time.unscaledDeltaTime);
        }
        Report("spray", frames);
        float busy = Report("spray, Drip alone", ticks);
        MelonLogger.Msg($"[Check] slowest gather {Surfaces.GatherMs:F1} ms, slowest read frame {Surfaces.ReadMs:F1} ms, {Surfaces.Status}, marks {paint.MarkCount}");
        Verdict(idle < 3, $"holding the can costs {idle:F1} ms per frame");
        Verdict(busy < 6, $"spraying costs {busy:F1} ms per frame");
        autoPress = false;
        yield return null;
        yield return null;
        TakeBack(false);
    }

    // Time this mod takes in each frame. The frame time also holds everything else running on the machine.
    readonly List<float> ticks = new();

    IEnumerator CheckMaterials(string filter)
    {
        var eye = View.transform.position;
        foreach (var renderer in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
        {
            if (!renderer.name.Contains(filter, StringComparison.OrdinalIgnoreCase) || renderer.bounds.SqrDistance(eye) > 25) continue;
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            var names = renderer.sharedMaterials.Select(m => m == null ? "none" : $"{m.name} [{m.shader.name}] queue {m.renderQueue}");
            MelonLogger.Msg($"[Check] {renderer.name}, paintable {Surfaces.Get(renderer) != null}, vertices {mesh?.vertexCount}, parts {mesh?.subMeshCount}: {string.Join("; ", names)}");
        }
        yield break;
    }

    static float Report(string name, List<float> frames)
    {
        if (frames.Count == 0) throw new Exception("no frames for " + name);
        var sorted = frames.OrderBy(f => f).ToList();
        float avg = sorted.Average() * 1000;
        MelonLogger.Msg($"[Check] {name} frames={sorted.Count} avg={avg:F1} ms p95={sorted[(int)(sorted.Count * .95f)] * 1000:F1} ms max={sorted[^1] * 1000:F1} ms");
        return avg;
    }

    IEnumerator CheckMenu(string mode)
    {
        if (mode == "off") { autoPalette = autoHold = false; yield break; }
        var ready = Ready();
        while (ready.MoveNext()) yield return ready.Current;
        autoPalette = true;
        yield return null;
        yield return null;
        Verdict(picker != null, "menu open");
    }

    // Stands in for the mouse in DrawTools: one frame of a held button over the named control.
    void CheckMouse(Rect[] controls, Func<int, Rect> colors, ref Vector2 mouse, ref bool click)
    {
        if (autoClick == null || !autoPalette) return;
        int i = Array.IndexOf(new[] { "normal", "glow", "new", "delete" }, autoClick);
        bool color = int.TryParse(autoClick, out int slot);
        autoClick = null;
        if (i < 0 && !color) { MelonLogger.Warning("[Check] click: normal, glow, new, delete or 1 to 8"); return; }
        mouse = (color ? colors(slot - 1) : controls[i]).center;
        click = true;
        MelonLogger.Msg("[Check] clicked");
    }
}
#endif
