/// <summary>
/// Every scene the game loads, in one place. These must match the scene file
/// names in Assets/Scenes (the builder uses them to name the files).
/// </summary>
public static class SceneNames
{
    public const string MainMenu = "MainMenu";
    public const string Level00 = "Level_00"; // World 0: the walk to the fallen castle
    public const string Level01 = "Level_01";
    public const string WorldMap = "WorldMap";
    public const string Reckoning = "Reckoning"; // back at the keep, facing the shadow (the final boss), once every level is cleared
    public const string Credits = "Credits";
}
