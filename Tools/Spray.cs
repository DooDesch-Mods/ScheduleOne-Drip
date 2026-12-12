using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    bool spraying;
    float hue = .96f, saturation = .9f, value = 1, pressure = .8f;
    Color Ink => Color.HSVToRGB(hue, saturation, value);
    int cap = 1;
    // English names double as translation keys.
    readonly string[] caps = { "Liner", "Classic", "Fat" };
    readonly float[] widths = { .012f, .038f, .092f };
    float Radius(float distance) => widths[cap] * (.36f + distance * .78f);
    RaycastHit previous;
    readonly List<Run> runs = new();

    // A drip running down from a spot that got too much paint.
    sealed class Run
    {
        public Guid Owner;
        public float Travel;
        public RaycastHit Hit;
        public float Width, Remaining, Speed;
        public Color Color;
    }

    void Stop()
    {
        if (!spraying && !wiping) return;
        wiping = false;
        spraying = false;
        previous = default;
        paint.End();
    }

    void Spray(RaycastHit hit, float dt)
    {
        float radius = Radius(hit.distance);
        float travel = spraying ? Vector3.Distance(previous.point, hit.point) : 0;
        bool continuous = spraying && previous.collider == hit.collider && travel < .65f &&
                          Vector3.Dot(previous.normal, hit.normal) > .75f;
        int n = continuous ? Mathf.Clamp(Mathf.CeilToInt(travel / (radius * .34f)), 1, 96) : 1;
        var ink = Ink;
        ink.a = 1 - Mathf.Exp(-pressure * dt * 28 / n);
        for (int i = 1; i < n; i++)
        {
            float f = (float)i / n;
            var p = Vector3.Lerp(previous.point, hit.point, f);
            var normal = Vector3.Lerp(previous.normal, hit.normal, f);
            if (hit.collider.Raycast(new Ray(p + normal * .05f, -normal), out var mid, .1f))
                paint.Dab(mid, radius, ink);
        }
        Guid owner = paint.Dab(hit, radius, ink);
        var down = Vector3.ProjectOnPlane(Vector3.down, hit.normal);
        var spot = down.sqrMagnitude > .0625f ? Deposit(hit, radius, dt * pressure) : null;
        if (spot != null && spot.Amount > .41f && runs.Count < 14)
        {
            spot.Amount = .16f;
            float offset = (float)random.NextDouble() - .5f;
            var start = hit.point + Vector3.Cross(down.normalized, hit.normal) * radius * offset;
            if (hit.collider.Raycast(new Ray(start + hit.normal * .035f, -hit.normal), out var head, .07f))
                runs.Add(new Run
                {
                    Hit = head,
                    Owner = owner,
                    Width = Mathf.Clamp(radius * .105f, .0025f, .009f),
                    Remaining = .08f + (float)random.NextDouble() * .24f,
                    Speed = .025f,
                    Color = Ink
                });
        }
        previous = hit;
        spraying = true;
    }

    void Flow(float dt)
    {
        if (dt <= 0 || runs.Count == 0) return;
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            var run = runs[i];
            run.Speed = Mathf.Min(.14f, run.Speed + dt * .11f);
            run.Travel += run.Speed * dt * Mathf.Clamp01(run.Remaining / .04f + .13f);
            if (run.Travel < run.Width * .5f) continue;
            float length = run.Travel;
            run.Travel = 0;
            int steps = Mathf.CeilToInt(length / (run.Width * .6f));
            for (int j = 0; j < steps; j++)
            {
                var h = run.Hit;
                var down = Vector3.ProjectOnPlane(Vector3.down, h.normal);
                if (h.collider == null || down.magnitude < .25f || !h.collider.Raycast(
                    new Ray(h.point + down.normalized * (length / steps) + h.normal * .015f, -h.normal), out run.Hit, .03f))
                { run.Remaining = 0; break; }
                run.Remaining -= length / steps;
                paint.Dab(run.Hit, run.Width * (run.Remaining < .006f ? 1.48f : 1), run.Color, run.Owner);
            }
            if (run.Remaining <= 0) runs.RemoveAt(i);
        }
        if (!spraying && !wiping && runs.Count == 0) paint.End();
    }
}
