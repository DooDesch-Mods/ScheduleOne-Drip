using UnityEngine;
using MelonLoader;

namespace Drip;

sealed partial class Paint
{
    readonly Dictionary<Guid, Stroke> byId = new();
    readonly HashSet<Stroke> pending = new();
    readonly Dictionary<int, Queue<string>> peers = new();
    readonly Queue<string> outgoing = new();
    int sequence;
    float nextBatch, nextJoin;
    bool joined;
    readonly HashSet<Guid> cancelled = new();
#if DEBUG
    public int Visible => strokes.Count(s=>s.Parts.Count>0);
    public string SampleDigest()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach(var s in strokes)
        {
            for(int i=0;i<s.Marks.Count;) writer.Write(Pack(s,i,s.Marks.Count,out i));
        }
        return $"{strokes.Sum(s=>s.Marks.Count)} marks "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buffer.ToArray()));
    }
#endif

    void Insert(Stroke s)
    {
        if (s.Order == 0 || path != null) s.Order = ++sequence;
        sequence = Math.Max(sequence, s.Order);
        strokes.Add(s);
        byId.Add(s.Id, s);
    }

    void Drop(Stroke s)
    {
        pending.Remove(s);
        byId.Remove(s.Id);
        if (path == null && s.Author == NativeBus.LocalPlayerId) cancelled.Add(s.Id);
        strokes.Remove(s);
        foreach (var part in s.Parts) dirty.Remove(part);
        foreach (var later in strokes)
            if (later.Order > s.Order && later.Removed.Count > 0)
                foreach (var part in s.Parts) later.Removed.Remove(part);
        s.Clear();
        if (s.Marks.Count > 0 && s.Marks[0].mark.Radius < 0)
        {
            // A later peer's overlapping wipe can still cover the same vertices.
            if (strokes.Any(x => x.Order > s.Order && x.Marks.Count > 0 && x.Marks[0].mark.Radius < 0)) Reapply();
            else foreach (var (part, removed) in s.Removed)
            {
                if (part.Surface == null) continue;
                part.Restore(removed);
                dirty.Add(part);
            }
            s.Removed.Clear();
        }
        changed = true;
        saveAt = Time.unscaledTime + 1;
    }

    void Connect()
    {
        if (!NativeBus.Start()) throw new InvalidOperationException("Drip network manager unavailable");
        NativeBus.HostReceived += ReceiveClient;
        NativeBus.ClientReceived += ReceiveHost;
        joined = path != null;
    }

    void Disconnect()
    {
        NativeBus.HostReceived -= ReceiveClient;
        NativeBus.ClientReceived -= ReceiveHost;
        NativeBus.Stop();
    }

    static string Removal(Guid id) => "-" + id.ToString("N");

    // Group consecutive samples on one collider to avoid repeating scene paths per point.
    static string Pack(Stroke s, int start, int limit, out int end)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        string key = s.Marks[start].key;
        end = start + 1;
        while (end < limit && end - start < 96 && s.Marks[end].key == key) end++;
        w.Write(s.Id.ToByteArray());
        w.Write(s.Author);
        w.Write(s.Order);
        w.Write(start);
        w.Write(key);
        for (int i = start; i < end; i++)
        {
            Mark m = s.Marks[i].mark;
            Write(w, m.Point); Write(w, m.Normal); w.Write(m.Radius);
            w.Write(m.Ink.r); w.Write(m.Ink.g); w.Write(m.Ink.b); w.Write(m.Ink.a);
        }
        return Convert.ToBase64String(buffer.ToArray());
    }

    void SendChange(string packet)
    {
        if (path == null) outgoing.Enqueue(packet);
        else foreach (var queue in peers.Values) queue.Enqueue(packet);
    }

    public void Sync()
    {
        DryWater();
        float now = Time.unscaledTime;
        if (!joined && now >= nextJoin)
        {
            nextJoin = now + 4;
            NativeBus.SendToHost("?");
        }
        if (now >= nextBatch)
        {
            SendWater();
            nextBatch = now + .06f;
            foreach (var s in pending)
            {
                while (s.Sent < s.Marks.Count)
                    SendChange(Pack(s, s.Sent, s.Marks.Count, out s.Sent));
            }
            pending.Clear();
        }
        if (path == null)
        {
            if (joined) for (int i = 0; i < 6 && outgoing.Count > 0; i++)
            {
                NativeBus.SendToHost(outgoing.Peek());
                outgoing.Dequeue();
            }
            return;
        }
        foreach (var pair in peers.ToArray())
        {
            int peer = pair.Key;
            var queue = pair.Value;
            if (string.IsNullOrEmpty(NativeBus.PeerPlayerId(peer))) { peers.Remove(peer); continue; }
            try
            {
                for (int i = 0; i < 6 && queue.Count > 0; i++)
                {
                    NativeBus.SendToPeer(peer, queue.Peek());
                    queue.Dequeue();
                }
            }
            catch (Exception e)
            {
                peers.Remove(peer);
                MelonLogger.Warning("Drip peer disconnected during sync: " + e.Message);
            }
        }
    }

    void ReceiveClient(int peer, string packet)
    {
        if (path == null) return;
        string author = NativeBus.PeerPlayerId(peer);
        if (string.IsNullOrEmpty(author)) return;
        if (packet == "?")
        {
            var queue = new Queue<string>();
            peers[peer] = queue;
            queue.Enqueue("!");
            foreach (var s in strokes)
                for (int i = 0; i < s.Sent;) queue.Enqueue(Pack(s, i, s.Sent, out i));
            MelonLogger.Msg($"Drip host queued {strokes.Count} strokes for peer {peer}");
            return;
        }
        if (peers.ContainsKey(peer)) Apply(packet, author);
    }

    void ReceiveHost(string packet)
    {
        if (path != null) return;
        if (packet == "!") { joined = true; MelonLogger.Msg("Drip joined host canvas"); return; }
        Apply(packet, null);
    }

    void Apply(string packet, string sender)
    {
        if (packet.StartsWith("~")) { ReceiveWater(packet, sender); return; }
        if (packet.StartsWith("-"))
        {
            if (!Guid.TryParseExact(packet.Substring(1), "N", out var removed)) return;
            cancelled.Remove(removed);
            if (
               byId.TryGetValue(removed, out var target) && (sender == null || sender == target.Author))
            {
                Drop(target);
                if (sender != null) SendChange(packet);
            }
            return;
        }
        if (packet.Length > 16384) throw new InvalidDataException("Oversized Drip batch");
        using var b = new MemoryStream(Convert.FromBase64String(packet));
        using var r = new BinaryReader(b);
        var id = new Guid(r.ReadBytes(16));
        if (cancelled.Contains(id)) return;
        string author = r.ReadString();
        int order = r.ReadInt32(), start = r.ReadInt32();
        string key = r.ReadString();
        long bytes = b.Length - b.Position;
        if (id == Guid.Empty || author.Length > 128 || sender != null && sender != author ||
           bytes <= 0 || bytes % 32 != 0 || bytes > 96 * 32 || key.Length > 4096 || !key.StartsWith("/") || !key.Contains(':'))
            throw new InvalidDataException("Invalid Drip stroke header");
        var marks = new List<Mark>();
        while (b.Position < b.Length)
        {
            var m = new Mark(Read(r), Read(r), r.ReadSingle(), new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()));
            if (!(m.Point.sqrMagnitude < 1e14f && Mathf.Abs(m.Normal.sqrMagnitude - 1) < .05f &&
                ((m.Radius >= .001f && m.Radius <= .34f) || m.Radius == -WipeRadius)))
                throw new InvalidDataException("Invalid Drip stroke sample");
            marks.Add(m);
        }
        bool known = byId.TryGetValue(id, out var s);
        if (known && s.Author != author) return;
        bool wiping = marks[0].Radius < 0;
        if (marks.Any(m => (m.Radius < 0) != wiping) || known && (s.Marks[0].mark.Radius < 0) != wiping)
            throw new InvalidDataException("Mixed paint and sponge batch");
        if (sender == null && known && author == NativeBus.LocalPlayerId && s.Marks.Count > start)
        {
            if (order != s.Order)
            {
                s.Order = order;
                foreach (var part in s.Parts) part.Sort(order);
                strokes.Sort((a, b) => a.Order.CompareTo(b.Order));
                Reapply();
            }
            return;
        }
        if (start != (known ? s.Marks.Count : 0)) return;
        var surface = Resolve(key);
        if (!known)
        {
            s = new Stroke { Id = id, Author = author, Order = order };
            Insert(s);
            if (sender == null) strokes.Sort((a, b) => a.Order.CompareTo(b.Order));
        }
        foreach (var m in marks)
        {
            s.Marks.Add((key, m));
            if (surface != null) Draw(s, surface, m, s.Order);
        }
        s.Sent = s.Marks.Count;
        if (!wiping && strokes.Any(x => x.Order > s.Order && x.Marks.Count > 0 && x.Marks[0].mark.Radius < 0)) Reapply();
        if (sender != null)
        {
            SendChange(Pack(s, start, s.Sent, out _));
            changed = true;
            saveAt = Time.unscaledTime + 1;
        }
    }
}
