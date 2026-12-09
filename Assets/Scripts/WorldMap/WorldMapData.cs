using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The levels on the map, in the same order as the map's spots: for each territory, its
/// two level spots and then its castle (the boss). Edit Assets/Data/WorldMapData.asset in
/// the Inspector: each level's name, its scene (which also has to be in Build Settings),
/// and the level that must be cleared before it opens.
/// </summary>
[CreateAssetMenu(fileName = "WorldMapData", menuName = "Game/World Map Data")]
public class WorldMapData : ScriptableObject
{
    public List<WorldInfo> worlds = new List<WorldInfo>();
}

[System.Serializable]
public class WorldInfo
{
    public string displayName = "World";

    [Tooltip("Scene to load when the level is entered.")]
    public string sceneName = "";

    [Tooltip("Scene that must be cleared before this one opens. Empty: open from the start.")]
    public string requires = "";

    /// <summary>The scene its spot leads to: World 1's leads to the Reckoning while the keep calls him.</summary>
    public string SceneToLoad => sceneName == SceneNames.Level01 && GameProgress.KeepCalls ? SceneNames.Reckoning : sceneName;

    public bool IsPlayable => !string.IsNullOrEmpty(sceneName) && (string.IsNullOrEmpty(requires) || GameProgress.IsCleared(requires));
    public bool IsCleared => GameProgress.IsCleared(sceneName);
}
