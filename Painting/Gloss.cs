using UnityEngine;

namespace Drip;

// Fresh paint is wet and turns matt while it dries. Every mark carries the time it was sprayed, and Paint.shader does
// the rest. Every player's game does this for the marks it sees arrive, so nothing of it is saved or sent.
sealed partial class Paint
{
    // Same as in Paint.shader.
    const float GlossTime = 7;
    const float LongDry = -1e6f;
    float lastFresh = LongDry;
    // Set while marks are drawn that were sprayed just now, not loaded or brought back.
    bool fresh;
    // The host's older paint arrives first after joining, up to the end mark.
    bool caughtUp;
#if DEBUG
    public bool CanBeWet => inks[0].shader == inkShader;
    public int WetCount => strokes.Sum(s => s.Parts.Sum(p => p.Wet(Time.time - GlossTime)));
#endif

    static Material Ink(Look look, Texture2D dot)
    {
        bool glow = (look & Look.Glow) != 0;
        if (inkShader != null && inkShader.isSupported)
        {
            var ink = new Material(inkShader) { mainTexture = dot, renderQueue = 3000 };
            ink.SetFloat("_Glow", glow ? 1 : 0);
            ink.SetFloat("_Now", Time.time);
            return ink;
        }
        MelonLoader.MelonLogger.Warning("Drip paint shader unavailable, fresh paint stays matt");
        return glow ? new Material(Shader.Find("Sprites/Default")) { mainTexture = dot } : LitInk(dot);
    }

    void Dry()
    {
        if (Time.time - lastFresh > GlossTime + 1) return;
        foreach (var ink in inks) ink.SetFloat("_Now", Time.time);
    }
}
