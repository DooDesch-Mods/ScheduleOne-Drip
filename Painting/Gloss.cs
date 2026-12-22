using UnityEngine;

namespace Drip;

// Fresh paint shines like a wet film and turns matt while it dries. Every player's game does this for the marks
// it sees arrive, so nothing of it is saved or sent.
sealed partial class Paint
{
    // Same as in Gloss.shader.
    const float GlossTime = 7;
    Material gloss;
    readonly List<Batch> shine = new();
    readonly Dictionary<(Surface, int, int, int, int), (Batch batch, int spot)> shining = new();
    // Set while marks are drawn that were sprayed just now, not loaded or brought back.
    bool fresh;
    // The host's older paint arrives first after joining, up to the end mark.
    bool caughtUp;
#if DEBUG
    public int ShineCount => shine.Sum(b => b.Spots.Count(s => Time.time - b.times[s.Start].x < GlossTime));
#endif

    void StartGloss()
    {
        if (glossShader == null || !glossShader.isSupported)
            MelonLoader.MelonLogger.Warning("Drip wet paint shader unavailable, fresh paint stays matt");
        else gloss = new Material(glossShader);
    }

    // Uses what Stamper cut out for the mark.
    void Shine(Surface surface, Mark mark, Stroke stroke)
    {
        if (gloss == null || mark.Radius < .0022f) return;
        float now = Time.time;
        // One film per spot: marks lie close together and would add up to a white layer.
        int size = (int)MathF.Round(MathF.Log2(mark.Radius));
        float cell = MathF.Pow(2, size) * .6f;
        var scale = surface.Scale;
        var key = (surface, (int)MathF.Floor(mark.Point.x * scale.x / cell), (int)MathF.Floor(mark.Point.y * scale.y / cell),
            (int)MathF.Floor(mark.Point.z * scale.z / cell), size);
        if (shining.TryGetValue(key, out var known))
        {
            var spot = known.batch.Spots[known.spot];
            if (now - known.batch.times[spot.Start].x < .5f) return;
            known.batch.Time(spot, now);
            known.batch.Spots[known.spot] = spot with { Owner = stroke };
            known.batch.LastWet = now;
            dirty.Add(known.batch);
            return;
        }
        var part = shine.FindLast(b => b.Surface == surface && !b.Full);
        if (part == null)
        {
            part = new Batch(surface, gloss, 32001, true, null) { times = new(), Spots = new() };
            shine.Add(part);
        }
        // Soft marks fade out towards the edge, where a film would shine on the bare wall.
        part.AddSpot(mark, now, stroke, (stroke.Look & Look.Hard) != 0 ? .95f : .7f);
        part.LastWet = now;
        shining[key] = (part, part.Spots.Count - 1);
        dirty.Add(part);
    }

    void DryShine()
    {
        if (shine.Count == 0) return;
        gloss.SetFloat("_Now", Time.time);
        for (int i = shine.Count - 1; i >= 0; i--)
        {
            var part = shine[i];
            if (part.Surface.Alive && Time.time - part.LastWet < GlossTime) continue;
            foreach (var key in shining.Where(s => s.Value.batch == part).Select(s => s.Key).ToList()) shining.Remove(key);
            dirty.Remove(part);
            part.Dispose();
            shine.RemoveAt(i);
        }
    }

    // Undone paint takes its shine along.
    void Dull(Stroke stroke)
    {
        foreach (var part in shine)
            foreach (var spot in part.Spots)
                if (spot.Owner == stroke) { part.Time(spot, -1e6f); dirty.Add(part); }
    }

    // The sponge leaves its own film.
    void Dull(Surface surface, Vector3 point, float radius)
    {
        foreach (var part in shine)
        {
            if (part.Surface != surface) continue;
            foreach (var spot in part.Spots)
            {
                if (Vector3.Scale(spot.Mark.Point - point, surface.Scale).sqrMagnitude > radius * radius) continue;
                part.Time(spot, -1e6f);
                dirty.Add(part);
            }
        }
    }

    void ClearShine()
    {
        foreach (var part in shine) part.Dispose();
        shine.Clear();
        shining.Clear();
        if (gloss != null) UnityEngine.Object.Destroy(gloss);
    }
}
