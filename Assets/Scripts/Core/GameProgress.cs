using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Which levels have been cleared, and the last one entered from the map, saved in
/// PlayerPrefs. LevelManager marks a level cleared at its goal; the map opens the levels
/// that need it.
/// </summary>
public static class GameProgress
{
    const string ClearedKeyPrefix = "Cleared:";
    const string LastLevelKey = "LastLevel";
    const string FinaleSeenKey = "FinaleSeen";
    const string GoldenBladeKey = "GoldenBlade";
    const string SaveVersionKey = "SaveVersion";

    // Raise it to start every player over once: a save from an older build (cheats and all) is
    // dropped the first time the new one runs; the volume and screen settings stay.
    const int SaveVersion = 2;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void DropOldSave()
    {
        if (PlayerPrefs.GetInt(SaveVersionKey, 0) == SaveVersion)
            return;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            PlayerPrefs.DeleteKey(ClearedKeyPrefix + System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i)));
        PlayerPrefs.DeleteKey(LastLevelKey);
        PlayerPrefs.DeleteKey(FinaleSeenKey);
        PlayerPrefs.DeleteKey(GoldenBladeKey);
        PlayerPrefs.SetInt(SaveVersionKey, SaveVersion);
        PlayerPrefs.Save();
    }

    public static bool IsCleared(string sceneName) => PlayerPrefs.GetInt(ClearedKeyPrefix + sceneName, 0) == 1;

    /// <summary>The level just cleared for the first time, until the map has shown it (see WorldMapManager).</summary>
    public static string JustCleared { get; set; }

    public static void MarkCleared(string sceneName)
    {
        if (!IsCleared(sceneName))
            JustCleared = sceneName;
        PlayerPrefs.SetInt(ClearedKeyPrefix + sceneName, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Not cleared after all (the map's cheat that opens the final boss again, see MapCheats).</summary>
    public static void MarkUncleared(string sceneName)
    {
        PlayerPrefs.DeleteKey(ClearedKeyPrefix + sceneName);
        PlayerPrefs.Save();
    }

    /// <summary>The map's finale has played (see FinaleIntro): every level was cleared.</summary>
    public static bool FinaleSeen
    {
        get => PlayerPrefs.GetInt(FinaleSeenKey, 0) == 1;
        set { PlayerPrefs.SetInt(FinaleSeenKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>The keep calls him back: World 1's spot glows yellow and leads to the Reckoning, until he's faced the shadow.</summary>
    public static bool KeepCalls => FinaleSeen && !IsCleared(SceneNames.Reckoning);

    /// <summary>He chose "No more running" (see Reckoning): his blades never use up their meter, and ultimates come back in 3 seconds.</summary>
    public static bool GoldenBlade
    {
        get => PlayerPrefs.GetInt(GoldenBladeKey, 0) == 1;
        set { PlayerPrefs.SetInt(GoldenBladeKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>The level last entered from the map: he's back on its spot afterwards.</summary>
    public static string LastLevel
    {
        get => PlayerPrefs.GetString(LastLevelKey, "");
        set => PlayerPrefs.SetString(LastLevelKey, value);
    }
}
