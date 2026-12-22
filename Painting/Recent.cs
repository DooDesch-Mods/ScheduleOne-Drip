using UnityEngine;

namespace Drip;

// The colors this player sprayed last, newest first. They are read from the strokes, so they come back with a save.
// Colors sprayed since loading stay listed even when their strokes are undone.
sealed partial class Paint
{
    public const int RecentCount = 8;
    public readonly record struct Shade(byte R, byte G, byte B, bool Glow)
    {
        public Shade(Color32 ink, Look look) : this(ink.r, ink.g, ink.b, (look & Look.Glow) != 0) { }
        public Color Color => new Color32(R, G, B, 255);
    }
    readonly List<Shade> used = new();

    void Use(Shade shade)
    {
        used.Remove(shade);
        used.Insert(0, shade);
        if (used.Count > RecentCount) used.RemoveAt(RecentCount);
    }

    public List<Shade> Recent()
    {
        var recent = new List<Shade>(used);
        for (int i = strokes.Count - 1; i >= 0 && recent.Count < RecentCount; i--)
        {
            var stroke = strokes[i];
            if (stroke.Marks.Count == 0 || stroke.Wiping || stroke.Author != NativeBus.LocalPlayerId) continue;
            var shade = new Shade(stroke.Marks[0].mark.Ink, stroke.Look);
            if (!recent.Contains(shade)) recent.Add(shade);
        }
        return recent;
    }
}
