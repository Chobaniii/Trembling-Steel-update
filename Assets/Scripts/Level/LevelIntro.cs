using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A level's opening. The screen starts covered by its area's sweep (wind for the sky,
/// leaves, snow, embers or ash), which blows off to the right over a wide shot of the
/// level, a looser gust of the same following it through. The camera then pushes in to
/// the knight while the level's name shows, and he can move once it gets there.
/// </summary>
public class LevelIntro : MonoBehaviour
{
    [Header("Sweep")]
    [SerializeField, Tooltip("Covers the screen: solid on the right, its streaky tail on the left. Hangs off the screen's right edge.")]
    RectTransform cover;

    [SerializeField, Tooltip("Loose bits that blow through after the cover.")]
    RectTransform gust;

    [SerializeField, Tooltip("Seconds for the cover to blow off the screen.")]
    float sweepTime = 0.8f;

    [SerializeField, Tooltip("How much faster the gust travels than the cover.")]
    float gustSpeed = 1.25f;

    [Header("Camera")]
    [SerializeField] Camera levelCamera;
    [SerializeField] CameraFollow follow;

    [SerializeField, Tooltip("How much more the opening shot shows than the game's view. 1 = no zoom; under 1 starts closer and pulls back.")]
    float wideShot = 1.6f;

    [SerializeField, Tooltip("Seconds the camera takes to push in to him.")]
    float zoomTime = 1.2f;

    [Header("Name")]
    [SerializeField] Text title;

    [SerializeField, Tooltip("Seconds the level's name stays up before it fades.")]
    float titleTime = 1.6f;

    [SerializeField] PlayerController player;

    void Awake()
    {
        player.InputEnabled = false; // in Awake, so nothing that waits for him in its Start begins early
        cover.gameObject.SetActive(true);
        gust.gameObject.SetActive(true);
        PlaceSweep(0f);
    }

    IEnumerator Start()
    {
        // The game's own shot first, then the opening one: wider, from the same bottom-left
        // corner, so it never shows below the ground or past the level's start.
        follow.SnapToTarget();
        follow.enabled = false;
        float gameSize = levelCamera.orthographicSize;
        float depth = levelCamera.transform.position.z;
        Vector2 corner = (Vector2)levelCamera.transform.position - new Vector2(gameSize * levelCamera.aspect, gameSize);
        Frame(corner, gameSize * wideShot, depth);

        while (SceneLoader.Instance.IsLoading) // the fade in from the last scene
            yield return null;

        for (float t = 0f; t < sweepTime; t += Time.deltaTime)
        {
            PlaceSweep(t / sweepTime);
            yield return null;
        }
        cover.gameObject.SetActive(false);
        StartCoroutine(ShowTitle());

        // The gust blows on through while the camera pushes in.
        for (float t = 0f; t < zoomTime; t += Time.deltaTime)
        {
            PlaceSweep((sweepTime + t) / sweepTime);
            Frame(corner, Mathf.Lerp(gameSize * wideShot, gameSize, Mathf.SmoothStep(0f, 1f, t / zoomTime)), depth);
            yield return null;
        }
        gust.gameObject.SetActive(false);
        Frame(corner, gameSize, depth);
        follow.enabled = true;
        follow.SnapToTarget();
        player.InputEnabled = true;
    }

    // Where the two layers are once the cover has made `progress` of its trip off the
    // screen (past 1 the cover is gone; the gust has further to go).
    void PlaceSweep(float progress)
    {
        float trip = cover.sizeDelta.x * progress;
        cover.anchoredPosition = new Vector2(trip, 0f);
        gust.anchoredPosition = new Vector2(gust.sizeDelta.x * 0.4f - cover.sizeDelta.x + trip * gustSpeed, 0f);
    }

    // Points the camera at the shot of this size whose bottom-left corner is `corner`.
    void Frame(Vector2 corner, float size, float depth)
    {
        levelCamera.orthographicSize = size;
        levelCamera.transform.position = new Vector3(corner.x + size * levelCamera.aspect, corner.y + size, depth);
    }

    // The name pops in, overshooting a little, stays, then fades.
    IEnumerator ShowTitle()
    {
        title.gameObject.SetActive(true);
        Color color = title.color;
        for (float t = 0f; t < 0.3f; t += Time.deltaTime)
        {
            title.transform.localScale = Vector3.one * (t < 0.2f ? Mathf.Lerp(0.4f, 1.15f, t / 0.2f) : Mathf.Lerp(1.15f, 1f, (t - 0.2f) / 0.1f));
            yield return null;
        }
        title.transform.localScale = Vector3.one;
        yield return new WaitForSeconds(titleTime);
        for (float t = 0f; t < 0.6f; t += Time.deltaTime)
        {
            title.color = new Color(color.r, color.g, color.b, 1f - t / 0.6f);
            yield return null;
        }
        title.gameObject.SetActive(false);
    }
}
