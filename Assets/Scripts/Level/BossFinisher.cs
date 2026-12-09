using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The finishing blow on a boss. Time stops on the last hit: the screen flashes white for an
/// instant and dims, and a black slash cuts diagonally across it. The slash hangs there,
/// shaking harder and harder, then the area's color runs into its middle (with a white-hot
/// core) and its element erupts along it: flames, ice crystals, lightning or leaves. It all
/// fades as time starts again, and the level is cleared. The boss (Enemy, Is Boss) plays it
/// as it dies.
/// </summary>
public class BossFinisher : MonoBehaviour
{
    public enum Element { Fire, Ice, Lightning, Leaves }

    [SerializeField, Tooltip("Covers the screen: the white flash, then the dimming.")] Image screen;
    [SerializeField, Tooltip("The black slash. It fills in from the left.")] Image slash;
    [SerializeField, Tooltip("The area's color, inside the slash.")] Image glow;
    [SerializeField, Tooltip("The white-hot line in the middle.")] Image core;

    [Header("The area's element")]
    [SerializeField] Element element;
    [SerializeField, Tooltip("Its sprites: the fire's animation frames, or the others' variants to pick from.")] Sprite[] effectSprites;
    [SerializeField, Tooltip("Where the slash runs, from its start to its end, as fractions of the screen.")] Vector2 slashFrom, slashTo;
    [SerializeField, Tooltip("How many bits of it along the slash.")] int effectCount = 16;
    [SerializeField, Tooltip("Canvas units per pixel of its sprites (the slash's own pixel size).")] float effectPixel = 4f;

    [Header("Timing (seconds)")]
    [SerializeField, Tooltip("The white flash: the impact frame.")] float flashTime = 0.08f;
    [SerializeField, Tooltip("How dark the screen goes behind the slash (0 to 1).")] float dimming = 0.55f;
    [SerializeField, Tooltip("For the slash to cut across the screen.")] float cutTime = 0.12f;
    [SerializeField, Tooltip("The black slash on its own, shaking, before the color comes in.")] float pauseTime = 2f;
    [SerializeField, Tooltip("How far the slash shakes by the end of the pause, in canvas units.")] float shake = 6f;
    [SerializeField, Tooltip("For the color to run in.")] float glowTime = 0.15f;
    [SerializeField, Tooltip("The element playing on the slash, with time stopped.")] float effectTime = 1.3f;
    [SerializeField] float fadeTime = 0.4f;

    class Bit
    {
        public Image image;
        public Vector2 drift;
        public float phase, delay;
    }

    readonly List<Bit> bits = new List<Bit>();
    bool played;

    void Awake() => SetVisible(false);

    // If the scene changes in the middle (Esc to the menu), time mustn't stay stopped.
    void OnDestroy() => Time.timeScale = 1f;

    public void Play()
    {
        if (played)
            return;
        played = true;
        StartCoroutine(Finish());
    }

    IEnumerator Finish()
    {
        Time.timeScale = 0f; // everything stops mid-swing; this runs on real time
        SetVisible(true);
        foreach (Image image in new[] { slash, glow, core })
            image.fillAmount = 0f;

        screen.color = new Color(1f, 1f, 1f, 0.9f);
        yield return new WaitForSecondsRealtime(flashTime);
        screen.color = new Color(0f, 0f, 0f, dimming);
        yield return Fill(slash, cutTime);

        // The pause: the slash trembles, more and more.
        for (float t = 0f; t < pauseTime; t += Time.unscaledDeltaTime)
        {
            slash.rectTransform.anchoredPosition = Random.insideUnitCircle * shake * t / pauseTime;
            yield return null;
        }
        slash.rectTransform.anchoredPosition = Vector2.zero;

        CreateBits();
        StartCoroutine(Fill(glow, glowTime));
        StartCoroutine(Fill(core, glowTime));
        for (float t = 0f; t < effectTime; t += Time.unscaledDeltaTime)
        {
            AnimateBits(t, 1f);
            yield return null;
        }

        Time.timeScale = 1f;
        Color slashColor = slash.color, glowColor = glow.color;
        for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
        {
            float left = 1f - t / fadeTime;
            screen.color = new Color(0f, 0f, 0f, dimming * left);
            slash.color = new Color(slashColor.r, slashColor.g, slashColor.b, left);
            glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, left);
            core.color = new Color(1f, 1f, 1f, left);
            AnimateBits(effectTime + t, left);
            yield return null;
        }
        SetVisible(false);
        foreach (Bit bit in bits)
            bit.image.gameObject.SetActive(false);

        if (LevelManager.Instance != null)
            LevelManager.Instance.CompleteLevel();
    }

    static IEnumerator Fill(Image image, float time)
    {
        for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
        {
            image.fillAmount = t / time;
            yield return null;
        }
        image.fillAmount = 1f;
    }

    // The element's bits, spread along the slash (not its pointed ends). Flames and
    // crystals stand on it (crystals jutting both ways); lightning and leaves are centered.
    void CreateBits()
    {
        Vector2 along = slashTo - slashFrom;
        Vector2 across = new Vector2(-along.y, along.x).normalized;
        for (int i = 0; i < effectCount; i++)
        {
            float t = Mathf.Lerp(0.1f, 0.9f, (i + Random.Range(-0.3f, 0.3f)) / (effectCount - 1));
            var rect = new GameObject("Bit", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(transform, false);
            rect.anchorMin = rect.anchorMax = slashFrom + along * t;
            bool standing = element == Element.Fire || element == Element.Ice;
            rect.pivot = new Vector2(0.5f, standing ? 0f : 0.5f);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = effectSprites[Random.Range(0, effectSprites.Length)];
            rect.sizeDelta = image.sprite.rect.size * effectPixel;
            if (element == Element.Ice && i % 2 == 1)
                rect.localScale = new Vector3(1f, -1f, 1f); // jutting down the other side

            float side = Random.value < 0.5f ? -1f : 1f;
            bits.Add(new Bit
            {
                image = image,
                drift = element == Element.Leaves ? (across * side * Random.Range(120f, 320f) + new Vector2(Random.Range(-60f, 60f), 0f)) : Vector2.zero,
                phase = Random.value,
                delay = element == Element.Ice ? 0.35f * i / effectCount : Random.Range(0f, 0.12f), // the ice freezes along it from the left
            });
        }
    }

    // Each bit, `t` seconds after the color came in, at `alpha`.
    void AnimateBits(float t, float alpha)
    {
        foreach (Bit bit in bits)
        {
            float age = t - bit.delay;
            RectTransform rect = bit.image.rectTransform;
            bit.image.gameObject.SetActive(age > 0f);
            if (age <= 0f)
                continue;

            float grow = Mathf.Min(1f, age / 0.12f);
            Color color = Color.white;
            switch (element)
            {
                case Element.Fire: // flickering, swaying a little, rising off the slash
                    bit.image.sprite = effectSprites[(int)((age + bit.phase) * 12f) % effectSprites.Length];
                    rect.localScale = new Vector3(1f, grow, 1f);
                    rect.anchoredPosition = new Vector2(Mathf.Sin((age + bit.phase) * 9f) * 3f, age * 10f);
                    break;
                case Element.Ice: // growing out of it, then staying
                    rect.localScale = new Vector3(grow, grow * Mathf.Sign(rect.localScale.y), 1f);
                    break;
                case Element.Lightning: // crackling: on and off, a different bolt each time
                    bool on = Random.value < 0.45f;
                    color.a = on ? 1f : 0f;
                    if (on)
                        bit.image.sprite = effectSprites[Random.Range(0, effectSprites.Length)];
                    rect.anchoredPosition = Random.insideUnitCircle * 6f;
                    break;
                case Element.Leaves: // bursting out of it and falling away, fluttering
                    rect.anchoredPosition = bit.drift * age + new Vector2(0f, -260f * age * age);
                    rect.localScale = new Vector3((int)((age + bit.phase) * 8f) % 2 == 0 ? 1f : -1f, 1f, 1f);
                    color.a = Mathf.Clamp01(2f - age * 1.2f);
                    break;
            }
            color.a *= alpha;
            bit.image.color = color;
        }
    }

    void SetVisible(bool visible)
    {
        foreach (Image image in new[] { screen, slash, glow, core })
            image.gameObject.SetActive(visible);
    }
}
