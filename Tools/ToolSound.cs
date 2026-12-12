using UnityEngine;
using Il2CppScheduleOne.Audio;

namespace Drip;

sealed class ToolSound
{
    readonly AudioSourceController controller;
    public readonly AudioSource Source;
    float level;

    public ToolSound(GameObject tool, AudioClip clip)
    {
        Source = tool.AddComponent<AudioSource>();
        Source.playOnAwake = false;
        Source.clip = clip;
        Source.loop = true;
        controller = tool.AddComponent<AudioSourceController>();
        controller.SetBaseVolume(0);
    }

    public void Update(bool playing, float gain, float fade, float dt)
    {
        // Fade the unscaled level. Schedule I applies master and FX settings separately.
        bool start = playing && !Source.isPlaying;
        level = Mathf.MoveTowards(start ? 0 : level, playing ? gain : 0, fade * dt);
        controller.SetBaseVolume(level);
        if (start) Source.Play();
        if (!playing && level == 0 && Source.isPlaying) Source.Stop();
    }
}
