using UnityEngine;

/// <summary>
/// Player-facing settings, saved with PlayerPrefs.
/// </summary>
public static class GameSettings
{
    const string MasterVolumeKey = "MasterVolume";

    /// <summary>0 to 1. Setting it applies it right away and stores it.</summary>
    public static float MasterVolume
    {
        get => PlayerPrefs.GetFloat(MasterVolumeKey, 1f);
        set
        {
            value = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(MasterVolumeKey, value);
            AudioListener.volume = value;
        }
    }

    /// <summary>Writes settings to disk. Call when the player leaves the options screen.</summary>
    public static void Save() => PlayerPrefs.Save();

    // Apply the saved volume as soon as the game starts, whichever scene it starts in.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ApplySavedSettings() => AudioListener.volume = MasterVolume;
}
