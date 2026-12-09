using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Runs the world map: holds the world data and the popup, and handles Esc
/// (close the popup if it's open, otherwise go back to the main menu). Back from a
/// level, the player starts on its spot.
/// Nodes and the player reach it through WorldMapManager.Instance.
/// </summary>
public class WorldMapManager : MonoBehaviour
{
    public static WorldMapManager Instance { get; private set; }

    [SerializeField] WorldMapData worldData;
    [SerializeField] WorldPopup popup;
    [SerializeField] InputActionReference backAction;

    public bool IsPopupOpen => popup.IsOpen;

    /// <summary>The finale's shot of the map is playing (see FinaleIntro): he can't move or open a level.</summary>
    public bool InCutscene { get; set; }

    /// <summary>
    /// True on the frame the popup closed. The same key (Enter / gamepad South)
    /// both closes the popup and interacts, so without this check one press
    /// would close it and immediately reopen it.
    /// </summary>
    public bool PopupJustClosed => popup.ClosedOnFrame == Time.frameCount;

    void Awake()
    {
        Instance = this;

        GameObject player = GameObject.FindWithTag("Player");
        foreach (WorldNode node in FindObjectsByType<WorldNode>(FindObjectsSortMode.None))
        {
            if (player != null && GetWorld(node.WorldIndex).sceneName == GameProgress.LastLevel)
                player.transform.position = node.transform.position;
        }
    }

    // Back from clearing a level for the first time: its spot is stamped cleared, then the ones it opened burst in.
    IEnumerator Start()
    {
        string cleared = GameProgress.JustCleared;
        GameProgress.JustCleared = null;
        if (cleared == null)
            yield break;
        while (SceneLoader.Instance.IsLoading)
            yield return null;
        WorldNode[] nodes = FindObjectsByType<WorldNode>(FindObjectsSortMode.None);
        foreach (WorldNode node in nodes.Where(node => GetWorld(node.WorldIndex).sceneName == cleared))
        {
            Sfx.Play(Sfx.Bank.nodeCleared, 0.8f, 0.02f);
            yield return node.Burst();
        }
        yield return new WaitForSeconds(0.3f);
        foreach (WorldNode node in nodes.Where(node => GetWorld(node.WorldIndex).requires == cleared))
        {
            Sfx.Play(Sfx.Bank.nodeUnlocked, 0.8f, 0.02f);
            yield return node.Burst();
        }
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void OnEnable() => backAction.action.Enable();

    void Update()
    {
        if (!backAction.action.WasPressedThisFrame() || InCutscene)
            return;

        if (popup.IsOpen)
            popup.Close();
        else
        {
            Sfx.Play(Sfx.Bank.menuBack, 0.7f, 0.03f);
            SceneLoader.Load(SceneNames.MainMenu);
        }
    }

    public WorldInfo GetWorld(int index) => worldData.worlds[index];

    /// <summary>Shows the popup for a world. Never loads a scene by itself.</summary>
    public void OpenWorld(int index)
    {
        if (IsPopupOpen || PopupJustClosed || InCutscene || SceneLoader.Instance.IsLoading)
            return;

        WorldInfo world = GetWorld(index);
        Sfx.Play(world.IsPlayable ? Sfx.Bank.nodeInteract : Sfx.Bank.levelLocked, 0.75f, 0.02f);
        popup.Open(world);
    }
}
