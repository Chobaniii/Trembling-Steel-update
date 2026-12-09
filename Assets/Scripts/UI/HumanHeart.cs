using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// World 0's single human heart in the top-left corner, beating lub-dub. At the end of
/// the world it stops: a few last, slower beats while the music fades, then it turns
/// grey and cracks (LevelManager plays Stop when he reaches the goal).
/// </summary>
public class HumanHeart : MonoBehaviour
{
    [SerializeField] Image image;
    [SerializeField] Sprite rest, beat, dead;
    [SerializeField, Tooltip("Heartbeats per minute.")] float beatsPerMinute = 66f;
    [SerializeField, Tooltip("Faded out while the heart stops.")] AudioSource music;
    [SerializeField, Tooltip("Pushes in a little on every beat (the Reckoning's ending). None in World 0.")] Camera pulse;

    float pulseSize;

    IEnumerator Start()
    {
        if (pulse != null)
            pulseSize = pulse.orthographicSize;
        while (true)
        {
            yield return Beat();
            yield return new WaitForSeconds(60f / beatsPerMinute - 0.3f);
        }
    }

    // Lub-dub: two quick beats.
    IEnumerator Beat()
    {
        for (int i = 0; i < 2; i++)
        {
            image.sprite = beat;
            if (pulse != null)
                pulse.orthographicSize = pulseSize * (i == 0 ? 0.95f : 0.97f);
            yield return new WaitForSeconds(0.1f);
            image.sprite = rest;
            if (pulse != null)
                pulse.orthographicSize = pulseSize;
            yield return new WaitForSeconds(0.1f);
        }
    }

    public IEnumerator Stop()
    {
        StopAllCoroutines();
        image.sprite = rest;
        float startVolume = music != null ? music.volume : 0f;
        float[] gaps = { 0.9f, 1.4f, 2.1f };
        for (int i = 0; i < gaps.Length; i++)
        {
            for (float t = 0f; t < gaps[i]; t += Time.deltaTime)
            {
                if (music != null)
                    music.volume = Mathf.Max(0f, music.volume - startVolume * Time.deltaTime / 3f);
                yield return null;
            }
            yield return Beat();
        }
        if (music != null)
            music.Stop();

        yield return new WaitForSeconds(1.2f);
        image.sprite = dead;
        yield return new WaitForSeconds(1.5f);
    }
}
