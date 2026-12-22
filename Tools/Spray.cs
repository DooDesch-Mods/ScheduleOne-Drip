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
    // The hard edge of the Liner fills more of its mark than the soft caps do.
    readonly float[] widths = { .0085f, .038f, .092f };
    bool glow;
    Paint.Look Look => (glow ? Paint.Look.Glow : 0) | (cap == 0 ? Paint.Look.Hard : 0);
    float Radius(float distance) => widths[cap] * (.36f + distance * .78f);
    Hit previous;
    readonly List<Run> runs = new();

    // A drip running down from a spot that got too much paint.
    sealed class Run
    {
        public Guid Owner;
        public float Travel;
        public Hit Hit;
        public float Width, Remaining, Speed;
        public Color Color;
    }

    // The mouse is held but points at nothing. The stroke stays open, so one press is one undo step.
    void Pause()
    {
        wiping = false;
        spraying = false;
        previous = default;
    }

    void Stop()
    {
        Pause();
        lastAim = Vector3.zero;
        paint.End();
    }

    // Where the can pointed in the last frame, also when nothing was there. Zero at the start of a mouse press.
    Vector3 lastAim;

    // Fills the way the aim took since the last frame and returns the ink for one mark. Rays from the eye find every
    // surface on the way, so a fast stroke is as closed across edges and off the end of an object as on a wall.
    Color Sweep(Vector3 eye, Vector3 toward, float distance, float dt)
    {
        float radius = Radius(distance);
        var from = spraying ? (previous.Point - eye).normalized : lastAim;
        toward = toward.normalized;
        float travel = from == Vector3.zero ? 0 : Vector3.Angle(from, toward) * Mathf.Deg2Rad;
        int n = travel is > 0 and < 1 ? Mathf.Clamp(Mathf.CeilToInt(travel * distance / (radius * .34f)), 1, 96) : 1;
        var ink = Ink;
        // Single marks of a hard edge show as a row of circles unless they cover well.
        ink.a = 1 - Mathf.Exp(-pressure * dt * (cap == 0 ? 112 : 28) / n);
        for (int i = 1; i < n; i++)
            if (Targets.Aim(new Ray(eye, Vector3.Lerp(from, toward, (float)i / n).normalized), out var mid))
                paint.Dab(mid, Radius(mid.Distance), ink, Look);
        lastAim = toward;
        return ink;
    }

    // The can points at nothing. What it passed on the way out still gets its paint.
    void Miss(Ray ray, float dt)
    {
        if (spraying) Sweep(ray.origin, ray.direction, previous.Distance, dt);
        else lastAim = ray.direction;
        Mist(ray.origin + ray.direction.normalized * 2, null, Radius(2), dt);
        Pause();
    }

    void Spray(Hit hit, float dt)
    {
        float radius = Radius(hit.Distance);
        var ink = Sweep(hit.Origin, hit.Point - hit.Origin, hit.Distance, dt);
        Guid owner = paint.Dab(hit, radius, ink, Look);
        var down = Vector3.ProjectOnPlane(Vector3.down, hit.Normal);
        var spot = down.sqrMagnitude > .0625f ? Deposit(hit, radius, dt) : null;
        if (spot != null && spot.Amount > .41f && runs.Count < 14)
        {
            spot.Amount = .16f;
            Relieve(spot);
            float offset = (float)random.NextDouble() - .5f;
            var start = hit.Point + Vector3.Cross(down.normalized, hit.Normal) * radius * offset;
            if (Surfaces.Follow(hit.Surface, new Ray(start + hit.Normal * .035f, -hit.Normal), .07f, out var head))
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
        Splatter(hit, radius, dt);
        Mist(hit.Point, hit.Normal, radius, dt);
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
                var down = Vector3.ProjectOnPlane(Vector3.down, h.Normal);
                if (!h.Surface.Alive || down.magnitude < .25f || !Surfaces.Follow(h.Surface,
                    new Ray(h.Point + down.normalized * (length / steps) + h.Normal * .015f, -h.Normal), .03f, out run.Hit))
                { run.Remaining = 0; break; }
                run.Remaining -= length / steps;
                paint.Dab(run.Hit, run.Width * (run.Remaining < .006f ? 1.48f : 1), run.Color, owner: run.Owner);
            }
            if (run.Remaining <= 0) runs.RemoveAt(i);
        }
    }
}
