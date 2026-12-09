using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Main menu: Play, World Map (once World 0 is beaten), Options and Quit. The first button is selected on start so
/// keyboard and gamepad work right away; the mouse works as usual.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [SerializeField] Button playButton;
    [SerializeField, Tooltip("Shown once World 0 is beaten: straight to the map.")] Button worldMapButton;
    [SerializeField] Button optionsButton;
    [SerializeField] Button quitButton;

    [SerializeField, Tooltip("The panel holding the three main buttons.")]
    CanvasGroup mainPanel;

    [SerializeField] OptionsMenu optionsMenu;

    void Awake()
    {
        playButton.onClick.AddListener(() => Go(SceneNames.Level00)); // the story starts in World 0
        worldMapButton.onClick.AddListener(() => Go(SceneNames.WorldMap));
        optionsButton.onClick.AddListener(OpenOptions);
        quitButton.onClick.AddListener(Quit);
        optionsMenu.Closed += CloseOptions;
    }

    void Start()
    {
        optionsMenu.gameObject.SetActive(false);
        worldMapButton.gameObject.SetActive(GameProgress.IsCleared(SceneNames.Level00));
        Select(playButton);
    }

    void Go(string scene)
    {
        mainPanel.interactable = false; // no more clicks while it loads
        Sfx.Play(Sfx.Bank.menuConfirm, 0.8f, 0.02f);
        SceneLoader.Load(scene);
    }

    void OpenOptions()
    {
        mainPanel.gameObject.SetActive(false);
        optionsMenu.Open();
    }

    void CloseOptions()
    {
        mainPanel.gameObject.SetActive(true);
        Select(optionsButton);
    }

    void Quit()
    {
#if UNITY_EDITOR
        // Application.Quit does nothing in the editor, so stop Play Mode instead.
        UnityEditor.EditorApplication.isPlaying = false;
#endif
        Application.Quit();
    }

    static void Select(Selectable selectable)
    {
        EventSystem.current.SetSelectedGameObject(selectable.gameObject);
    }
}
