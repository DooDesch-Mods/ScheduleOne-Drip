using UnityEngine;
using MelonLoader;

namespace Drip;

sealed partial class Paint
{
    const float Lifetime = 20;
    static Il2CppAssetBundle filmBundle;
    static Shader filmShader;
    Material film;
    bool waterFailed;
    public void Contact(Vector3 point, float pressure)
    {
        if (film != null) film.SetVector("_Pad", new Vector4(point.x, point.y, point.z, pressure));
    }
    readonly List<Batch> water = new();
#if DEBUG
    public int WaterCount=>water.Sum(b=>b.Spots.Count);
#endif
    readonly Dictionary<string, List<Mark>> wetOutgoing = new();

    sealed partial class Batch
    {
        public List<Vector2> times;
        public float LastWet;
        public bool retimed;
        public readonly record struct Spot(Mark Mark, int Start, int End);
        public List<Spot> Spots;

        public bool Refresh(Mark mark, Vector3 scale, float now, out bool renewed)
        {
            renewed = false;
            for (int i = Spots.Count - 1; i >= 0; i--)
            {
                var s = Spots[i];
                if (Vector3.Scale(s.Mark.Point - mark.Point, scale).sqrMagnitude > .0036f ||
                   Vector3.Dot(s.Mark.Normal, mark.Normal) < .85f) continue;
                if (now - times[s.Start].x < .8f) return true;
                for (int j = s.Start; j < s.End; j++) times[j] = new Vector2(now, 0);
                LastWet = now;
                renewed = retimed = true;
                return true;
            }
            return false;
        }

        public bool AddWater(Mark mark, float now)
        {
            int start = pos.Count;
            Stamp(mark);
            if (start == pos.Count) return false;
            Spots.Add(new Spot(mark, start, pos.Count));
            while (times.Count < pos.Count) times.Add(new Vector2(now, 0));
            LastWet = now;
            return true;
        }
    }

    bool StartWater()
    {
        if (waterFailed) return false;
        if (film != null) return true;
        try
        {
            if (filmShader == null)
            {
                using var stream = typeof(Paint).Assembly.GetManifestResourceStream("Drip.Art.dripfilm");
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                filmBundle ??= Il2CppAssetBundleManager.LoadFromMemory(bytes.ToArray());
                filmShader = filmBundle.LoadAsset<Shader>("Assets/Film.shader");
                if (filmShader == null || !filmShader.isSupported) throw new InvalidDataException("Unsupported water shader");
            }
            film = new Material(filmShader);
            film.SetFloat("_Now", Time.time);
            return true;
        }
        catch (Exception ex)
        {
            waterFailed = true;
            MelonLogger.Warning("Drip water unavailable, cleaning continues: " + ex);
            return false;
        }
    }

    public void Dampen(RaycastHit hit)
    {
        var c = hit.collider;
        var t = c.transform;
        var m = new Mark(t.InverseTransformPoint(hit.point), t.InverseTransformDirection(hit.normal), WipeRadius, default);
        if (!WaterAt(c, m) || path != null && peers.Count == 0) return;
        var key = Key(c);
        if (!wetOutgoing.TryGetValue(key, out var marks)) wetOutgoing[key] = marks = new();
        marks.Add(m);
    }

    bool WaterAt(Collider surface, Mark m)
    {
        if (!StartWater()) return false;
        float now = Time.time;
        var scale = surface.transform.lossyScale;
        Batch dest = null;
        for (int i = water.Count - 1; i >= 0; i--)
        {
            var b = water[i];
            if (b.Surface != surface) continue;
            if (b.Refresh(m, scale, now, out bool renewed))
            {
                if (renewed) dirty.Add(b);
                return renewed;
            }
            if (dest == null && !b.Full) dest = b;
        }
        if (dest == null)
        {
            dest = new Batch(surface, film, -1, true) { times = new(), Spots = new(), LastWet = now };
            water.Add(dest);
        }
        if (!dest.AddWater(m, now)) return false;
        dirty.Add(dest);
        return true;
    }

    void DryWater()
    {
        if (water.Count == 0) return;
        float now = Time.time;
        film.SetFloat("_Now", now);
        for (int i = water.Count - 1; i >= 0; i--)
        {
            var b = water[i];
            if (b.Surface != null && now - b.LastWet < Lifetime) continue;
            dirty.Remove(b);
            b.Dispose();
            water.RemoveAt(i);
        }
    }

    void ClearWater()
    {
        foreach (var b in water) b.Dispose();
        water.Clear();
        if (film != null) UnityEngine.Object.Destroy(film);
    }

    // Only live gestures travel over the network. Save and undo contain pigment edits only.
    void SendWater()
    {
        foreach (var (key, marks) in wetOutgoing)
            for (int start = 0; start < marks.Count; start += 48)
            {
                using var buf = new MemoryStream();
                using var w = new BinaryWriter(buf);
                w.Write(key);
                for (int i = start; i < Math.Min(start + 48, marks.Count); i++)
                {
                    Write(w, marks[i].Point);
                    Write(w, marks[i].Normal);
                }
                SendChange("~" + Convert.ToBase64String(buf.ToArray()));
            }
        wetOutgoing.Clear();
    }

    void ReceiveWater(string packet, string sender)
    {
        if (packet.Length > 16384) throw new InvalidDataException("Oversized water packet");
        using var buf = new MemoryStream(Convert.FromBase64String(packet.Substring(1)));
        using var r = new BinaryReader(buf);
        string key = r.ReadString();
        long size = buf.Length - buf.Position;
        if (size <= 0 || size % 24 != 0 || size > 48 * 24 || key.Length > 4096 || !key.StartsWith("/") || !key.Contains(':'))
            throw new InvalidDataException("Invalid water packet");
        var surface = Resolve(key);
        if (surface == null) return;
        var t = surface.transform;
        bool applied = false;
        while (buf.Position < buf.Length)
        {
            var point = Read(r);
            var normal = Read(r);
            if (!(point.sqrMagnitude < 1e14f && Mathf.Abs(normal.sqrMagnitude - 1) < .05f))
                throw new InvalidDataException("Invalid water sample");
            if (Targets.Visible(surface, t.TransformPoint(point)))
                applied |= WaterAt(surface, new Mark(point, normal, WipeRadius, default));
        }
        if (sender != null && applied) SendChange(packet);
    }
}
