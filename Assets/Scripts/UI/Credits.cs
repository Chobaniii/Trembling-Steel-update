using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The credits rolling up the screen; at the end, or on a button press, back to the main menu.</summary>
public class Credits : MonoBehaviour
{
    /// <summary>When the credits' music started, if it already has (the Reckoning's last words): it plays on from there.</summary>
    public static float MusicStartedAt = -1f;

    [SerializeField, Tooltip("Rolls up from below the screen.")] RectTransform roll;
    [SerializeField] AudioSource music;
    [SerializeField, Tooltip("Pixels per second.")] float speed = 80f;
    [SerializeField, Tooltip("How far it rolls before the main menu, in pixels.")] float length = 2400f;
    [SerializeField] InputActionReference[] skipActions;

    float rolled;

    void Start()
    {
        if (MusicStartedAt >= 0f)
            music.time = (Time.unscaledTime - MusicStartedAt) % music.clip.length;
        MusicStartedAt = -1f;
    }

    void OnEnable()
    {
        foreach (InputActionReference skip in skipActions)
            skip.action.Enable();
    }

    void Update()
    {
        rolled += speed * Time.deltaTime;
        roll.anchoredPosition = new Vector2(roll.anchoredPosition.x, rolled);
        bool skipped = rolled > 1f && System.Array.Exists(skipActions, skip => skip.action.WasPressedThisFrame());
        if ((rolled >= length || skipped) && !SceneLoader.Instance.IsLoading)
        {
            enabled = false;
            SceneLoader.Load(SceneNames.MainMenu);
        }
    }
}
