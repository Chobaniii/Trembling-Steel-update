using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the sound effects (SoundBank) from a few shared audio sources that last the whole
/// game. A random clip of an event's, never the one it played last, a little higher or lower
/// each time so repeats don't sound mechanical.
/// </summary>
public static class Sfx
{
    static SoundBank bank;
    static AudioSource[] sources;
    static int next;
    static readonly Dictionary<AudioClip[], int> last = new Dictionary<AudioClip[], int>();

    public static SoundBank Bank => bank != null ? bank : bank = Resources.Load<SoundBank>("SoundBank");

    /// <summary>The last clip played (for checking what an event sounds like).</summary>
    public static AudioClip Last { get; private set; }

    /// <summary>One of these clips, at this volume, its pitch up to `jitter` either way.</summary>
    public static void Play(AudioClip[] clips, float volume = 0.85f, float jitter = 0.04f)
    {
        if (clips == null || clips.Length == 0)
            return;
        int pick = Random.Range(0, clips.Length);
        if (clips.Length > 1 && last.TryGetValue(clips, out int previous) && pick == previous)
            pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
        last[clips] = pick;
        Play(clips[pick], volume, 1f + Random.Range(-jitter, jitter));
    }

    /// <summary>The clip of this type (an enemy's attack sounds), or a random one if there's no such type.</summary>
    public static void PlayType(AudioClip[] clips, int type, float volume = 0.85f)
    {
        if (clips != null && type >= 0 && type < clips.Length)
            Play(clips[type], volume, 1f + Random.Range(-0.03f, 0.03f));
        else
            Play(clips, volume);
    }

    /// <summary>This clip at this pitch (the options' slider, higher the louder).</summary>
    public static void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip == null)
            return;
        if (sources == null || sources[0] == null)
        {
            var holder = new GameObject("Sfx");
            Object.DontDestroyOnLoad(holder);
            sources = new AudioSource[8];
            for (int i = 0; i < sources.Length; i++)
                sources[i] = holder.AddComponent<AudioSource>();
        }
        Last = clip;
        AudioSource source = sources[next];
        next = (next + 1) % sources.Length; // the oldest makes way
        source.pitch = pitch;
        source.PlayOneShot(clip, volume);
    }
}
