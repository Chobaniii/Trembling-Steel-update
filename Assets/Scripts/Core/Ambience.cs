using System.Collections;
using UnityEngine;

/// <summary>
/// A scene's place sounds (SoundBank.places): its loops, quietly under the music, each from a
/// random moment, and now and then one of the sounds heard there (a crow, a drip, thunder).
/// </summary>
public class Ambience : MonoBehaviour
{
    [SerializeField] SoundBank.Where place;

    void Start()
    {
        SoundBank.Place sound = Sfx.Bank.places[(int)place];
        foreach (AudioClip loop in sound.loops)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = loop;
            source.loop = true;
            source.volume = sound.volume;
            source.Play();
            source.time = Random.Range(0f, loop.length * 0.9f);
        }
        foreach (SoundBank.Accent accent in sound.accents)
            StartCoroutine(NowAndThen(accent));
    }

    IEnumerator NowAndThen(SoundBank.Accent accent)
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(accent.every.x, accent.every.y));
            Sfx.Play(accent.clips, accent.volume * Random.Range(0.8f, 1f), 0.06f);
        }
    }
}
