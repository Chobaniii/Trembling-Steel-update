using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Loads scenes behind a fade to black, and lets other scripts use the same fade
/// (the boss castles' doors use it).
///
/// Every scene contains a SceneLoader prefab so the settings can be tweaked in the
/// Inspector. The first one to wake up survives scene changes; copies in later
/// scenes delete themselves. If a scene has none, one is created on first use.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    [SerializeField, Tooltip("Seconds to fade out before a scene change, and again to fade in after it.")]
    float sceneFadeDuration = 0.4f;

    [SerializeField] Color fadeColor = Color.black;

    static SceneLoader instance;
    CanvasGroup fadeGroup;

    public static SceneLoader Instance
    {
        get
        {
            if (instance == null)
                new GameObject("SceneLoader").AddComponent<SceneLoader>(); // Awake assigns instance
            return instance;
        }
    }

    /// <summary>True while a scene change is in progress.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>Fade out, load the scene, fade back in.</summary>
    public static void Load(string sceneName) => Instance.StartLoad(sceneName);

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        CreateFadeOverlay();
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    void StartLoad(string sceneName)
    {
        if (IsLoading)
            return; // ignore double clicks and repeated triggers

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Can't load scene '{sceneName}'. Is it in File > Build Profiles (Build Settings)?");
            return;
        }

        StartCoroutine(LoadRoutine(sceneName));
    }

    IEnumerator LoadRoutine(string sceneName)
    {
        IsLoading = true;
        Sfx.Play(Sfx.Bank.sceneChange, 0.8f, 0.02f);
        yield return FadeTo(1f, sceneFadeDuration);
        yield return SceneManager.LoadSceneAsync(sceneName);
        yield return FadeTo(0f, sceneFadeDuration);
        IsLoading = false;
    }

    /// <summary>
    /// Fades the overlay to an alpha (0 = clear, 1 = fully black).
    /// Use it from a coroutine: <c>yield return SceneLoader.Instance.FadeTo(1f, 0.25f);</c>
    /// The fade runs on the SceneLoader itself, so it finishes even if the caller goes away.
    /// </summary>
    public Coroutine FadeTo(float targetAlpha, float duration) => StartCoroutine(FadeRoutine(targetAlpha, duration));

    IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        fadeGroup.blocksRaycasts = true; // no clicking through while the screen fades
        float startAlpha = fadeGroup.alpha;

        // Unscaled time so fades still work if the game is ever paused with timeScale = 0.
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            fadeGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t / duration);
            yield return null;
        }

        fadeGroup.alpha = targetAlpha;
        fadeGroup.blocksRaycasts = targetAlpha > 0f;
    }

    // A full-screen image on its own canvas, drawn above all other UI.
    void CreateFadeOverlay()
    {
        var canvasObject = new GameObject("FadeCanvas", typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup));
        canvasObject.transform.SetParent(transform, false);

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        fadeGroup = canvasObject.GetComponent<CanvasGroup>();
        fadeGroup.alpha = 0f;
        fadeGroup.blocksRaycasts = false;
        fadeGroup.interactable = false;

        var imageObject = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        imageObject.transform.SetParent(canvasObject.transform, false);
        var rect = imageObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        imageObject.GetComponent<Image>().color = fadeColor;
    }
}
