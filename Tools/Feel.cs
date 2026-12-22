using UnityEngine;

namespace Drip;

// How the can moves, sounds and mists. None of this changes the picture except Splatter.
public sealed partial class Mod
{
    const float ShakeTime = .62f, ShakeRate = 6.5f;
    // The kick pushes the can back and swings out like a spring.
    float kick, kickSpeed, lean;
    float shaking, downFor, upFor;
    int swings;
    // The hole of the nozzle in Drip.mesh.
    static readonly Vector3 tip = new(0, .104f, .011f);
    (float, float, float) shakenInk;
    readonly AudioClip[] mists = new AudioClip[3];
    ToolSound knock;
    Puffs mist, neon;
    float mistDebt, speckDebt;
#if DEBUG
    int knocks, specks;
#endif

    void Shake()
    {
        shaking = ShakeTime;
        swings = 0;
        shakenInk = (hue, saturation, value);
    }

    float Spread(float extent) => (float)(random.NextDouble() * 2 - 1) * extent;

    void MoveCan(bool down, float dt)
    {
        if (picker == null && shakenInk != (hue, saturation, value)) Shake();
        if (down && downFor == 0) { kickSpeed -= .34f * (.5f + pressure * .5f); shaking = 0; }
        if (!down && downFor > 0) kickSpeed += .2f;
        downFor = down ? downFor + dt : 0;
        upFor = down ? 0 : upFor + dt;
        lean = Mathf.MoveTowards(lean, down ? 1 : 0, dt * 11);
        for (int i = 0; i < 4; i++)
        {
            kickSpeed += (-420 * kick - 17 * kickSpeed) * dt / 4;
            kick += kickSpeed * dt / 4;
        }
        var place = new Vector3(.164f, -.139f + .002f * Mathf.Sin(Time.time * 3), .309f + kick);
        var turn = new Vector3(5 + lean * 7 + kick * 700, 23, 14);
        if (down)
        {
            float buzz = .0008f * pressure;
            place += new Vector3(Spread(buzz), Spread(buzz), Spread(buzz));
            turn.z += Spread(.4f * pressure);
        }
        if (shaking > 0)
        {
            shaking = Mathf.Max(0, shaking - dt);
            float done = ShakeTime - shaking, swell = Mathf.Sin(Mathf.PI * done / ShakeTime);
            float swing = Mathf.Sin(done * ShakeRate * 2 * Mathf.PI);
            place.y += .026f * swell * swing;
            turn.z += 9 * swell * swing;
            turn.x -= 6 * swell * swing;
            // The ball hits the end of the can at every turning point.
            int turned = (int)(done * ShakeRate * 2 + .5f);
            if (turned > swings && shaking > 0) { swings = turned; Knock(swell); }
        }
        can.transform.localPosition = place;
        can.transform.localRotation = Quaternion.Euler(turn);
        nozzle.localPosition = Vector3.up * (-.003f * lean);
    }

    void SoundCan(bool down, float dt)
    {
        if (hiss.Source.clip != mists[cap])
        {
            hiss.Source.Stop();
            hiss.Source.clip = mists[cap];
        }
        float burst = down ? Mathf.Exp(-downFor / .07f) : 0;
        // Pressure drops when the button is let go.
        float drop = down ? 0 : Mathf.Min(.35f, upFor * 1.8f);
        hiss.Source.pitch = 1.08f - cap * .07f + (pressure - .5f) * .14f + burst * .24f - drop;
        hiss.Update(down, .22f * pressure * (1 + burst * .8f), down ? 9 : 1.1f, dt);
    }

    void Knock(float force)
    {
#if DEBUG
        knocks++;
#endif
        knock.Source.pitch = .94f + (float)random.NextDouble() * .16f;
        knock.Hit(.1f + .2f * force);
    }

    void CreateSounds()
    {
        for (int c = 0; c < mists.Length; c++)
        {
            // White noise through one filter: thin and sharp for the Liner, broad and low for the Fat cap.
            var samples = new float[22050];
            float last = 0, low = 0, thin = new[] { .95f, .8f, .45f }[c], body = new[] { 0f, .25f, .7f }[c];
            for (int i = 0; i < samples.Length; i++)
            {
                float s = (float)random.NextDouble() - .5f;
                low += (s - low) * .18f;
                samples[i] = (s - last * thin + low * body * 2) * new[] { .4f, .43f, .47f }[c];
                last = s;
            }
            mists[c] = Clip("Drip mist " + caps[c], samples);
        }
        var ball = new float[1764];
        for (int i = 0; i < ball.Length; i++)
        {
            float t = i / 22050f;
            float ring = Mathf.Sin(t * 2 * Mathf.PI * 2350) * Mathf.Exp(-t * 85) + .6f * Mathf.Sin(t * 2 * Mathf.PI * 3890) * Mathf.Exp(-t * 120) +
                         .5f * Mathf.Sin(t * 2 * Mathf.PI * 610) * Mathf.Exp(-t * 70);
            float tick = ((float)random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 700);
            ball[i] = (ring * .45f + tick * .5f) * Mathf.Clamp01(i / 6f);
        }
        hiss = new ToolSound(can, mists[cap]);
        // A source of its own, so a knock does not cut the hiss.
        var holder = new GameObject("Drip ball");
        holder.transform.SetParent(can.transform, false);
        knock = new ToolSound(holder, Clip("Drip ball", ball), false);
    }

    AudioClip Clip(string name, float[] samples)
    {
        var sound = AudioClip.Create(name, samples.Length, 1, 22050, false);
        modelAssets.Add(sound);
        if (!sound.SetData(samples, 0)) LoggerInstance.Warning(name + " audio unavailable");
        return sound;
    }

    void UpdateMist(Transform camera, float dt)
    {
        mist?.Update(camera, dt);
        neon?.Update(camera, dt);
    }

    // The cone from the nozzle to the target, and with a surface the cloud that bounces off it.
    void Mist(Vector3 target, Vector3? normal, float radius, float dt)
    {
        if (can == null || !can.activeSelf) return;
        var cloud = Cloud();
        mistDebt += dt * (70 + 110 * pressure);
        var from = nozzle.TransformPoint(tip);
        var jet = Ink;
        jet.a = (.35f + .4f * pressure) * (.85f + (float)random.NextDouble() * .15f);
        cloud.Jet = (from, Vector3.Lerp(from, target, .8f), radius * .6f, jet);
        while (mistDebt >= 1)
        {
            mistDebt--;
            if (cloud.Items.Count >= 180) continue;
            var ink = Ink;
            var end = target + UnityEngine.Random.insideUnitSphere * (radius * .55f);
            float life = Mathf.Max(.05f, Vector3.Distance(from, end) / 7.5f), age = (float)random.NextDouble() * Mathf.Min(dt, life * .5f);
            var speed = (end - from) / life;
            ink.a = .09f + .09f * pressure;
            cloud.Items.Add(new Puff
            {
                Position = from + speed * age, Velocity = speed, Life = life - age,
                Size = .006f + radius * .7f * age / life, Growth = radius * .7f / life, Ink = ink
            });
            if (normal is not { } n || random.NextDouble() > .3) continue;
            ink.a = .05f + .07f * pressure;
            var aside = Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere, n);
            cloud.Items.Add(new Puff
            {
                Position = end + n * (radius * .3f + .01f), Velocity = aside * (.25f + radius * 5) + n * .22f, Drag = 5,
                Life = .4f + Spread(.12f), Size = radius * .4f, Growth = radius * 1.7f + .02f, Ink = ink
            });
        }
    }

    // Glow paint shines in the air too, normal paint takes the light around it.
    Puffs Cloud()
    {
        if (glow ? neon != null : mist != null) return glow ? neon : mist;
        var soft = Texture(64, (x, y) =>
        {
            float r = new Vector2(x - .5f, y - .5f).magnitude * 2;
            float a = Mathf.Clamp01(1 - r);
            return new Color(1, 1, 1, a * a * (3 - 2 * a));
        });
        modelAssets.Add(soft);
        var material = glow ? new Material(Shader.Find("Sprites/Default")) { mainTexture = soft } : Paint.LitInk(soft);
        modelAssets.Add(material);
        var made = new Puffs(glow ? "Drip glow mist" : "Drip mist", material, !glow);
        if (glow) neon = made; else mist = made;
        return made;
    }

    // Loose droplets around the edge of the soft caps. They are marks of the stroke, so every player gets the same ones.
    void Splatter(Hit hit, float radius, float dt)
    {
        if (cap == 0) return;
        speckDebt += dt * pressure * (cap == 1 ? 9 : 20);
        while (speckDebt >= 1)
        {
            speckDebt--;
            float angle = Spread(Mathf.PI), far = radius * (.85f + .75f * (float)(random.NextDouble() * random.NextDouble()));
            var across = Vector3.Cross(hit.Normal, Mathf.Abs(hit.Normal.y) < .95f ? Vector3.up : Vector3.forward).normalized;
            var spot = hit.Point + (across * Mathf.Cos(angle) + Vector3.Cross(across, hit.Normal) * Mathf.Sin(angle)) * far;
            if (!Targets.Aim(new Ray(hit.Origin, (spot - hit.Origin).normalized), out var landed)) continue;
            var ink = Ink;
            ink.a = .75f + (float)random.NextDouble() * .25f;
            float size = .0018f + radius * (.02f + .06f * (float)(random.NextDouble() * random.NextDouble()));
            paint.Dab(landed, size, ink, Look);
#if DEBUG
            specks++;
#endif
        }
    }

    void ReleaseFeel()
    {
        mist?.Dispose();
        neon?.Dispose();
        mist = neon = null;
        knock = null;
        kick = kickSpeed = lean = shaking = downFor = upFor = mistDebt = speckDebt = 0;
    }
}
