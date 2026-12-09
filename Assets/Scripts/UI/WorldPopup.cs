using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The small window that opens when a level is selected on the map. Locked levels
/// (the one before isn't cleared yet) say so and grey out the Enter button.
/// </summary>
public class WorldPopup : MonoBehaviour
{
    [SerializeField] Text titleText;
    [SerializeField] Text messageText;
    [SerializeField] Button enterButton;
    [SerializeField] Text enterLabel;
    [SerializeField] Button closeButton;

    [SerializeField, TextArea] string lockedMessage = "Clear the level before it first.";
    [SerializeField] string unlockedMessage = "Ready!";
    [SerializeField] string clearedMessage = "Cleared! Play it again?";
    [SerializeField, Tooltip("World 1's while the keep calls him.")] string callingMessage = "Something waits in the keep.";
    [SerializeField] Color disabledLabelColor = new Color(1f, 1f, 1f, 0.35f);

    WorldInfo currentWorld;

    public bool IsOpen => gameObject.activeSelf;

    /// <summary>Frame number when the popup last closed (see WorldMapManager.PopupJustClosed).</summary>
    public int ClosedOnFrame { get; private set; } = -1;

    void Awake()
    {
        enterButton.onClick.AddListener(Enter);
        closeButton.onClick.AddListener(Close);
    }

    public void Open(WorldInfo world)
    {
        currentWorld = world;
        titleText.text = world.displayName;
        messageText.text = world.SceneToLoad != world.sceneName ? callingMessage : !world.IsPlayable ? lockedMessage : world.IsCleared ? clearedMessage : unlockedMessage;
        enterButton.interactable = world.IsPlayable;
        enterLabel.color = world.IsPlayable ? Color.white : disabledLabelColor;

        gameObject.SetActive(true);
        Sfx.Play(Sfx.Bank.popupOpen, 0.75f, 0.02f);
        StartCoroutine(SelectNextFrame(world.IsPlayable ? enterButton : closeButton));
    }

    public void Close()
    {
        gameObject.SetActive(false);
        Sfx.Play(Sfx.Bank.popupClose, 0.7f, 0.02f);
        ClosedOnFrame = Time.frameCount;
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    // Wait a frame before selecting a button: the Enter/South press that opened
    // the popup would otherwise also "click" the newly selected button.
    IEnumerator SelectNextFrame(Selectable selectable)
    {
        yield return null;
        EventSystem.current.SetSelectedGameObject(selectable.gameObject);
    }

    // A click on Enter while it's greyed out (a locked level) knocks, so it doesn't seem broken.
    void Update()
    {
        if (!enterButton.interactable && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame
            && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)enterButton.transform, Mouse.current.position.ReadValue()))
            Sfx.Play(Sfx.Bank.menuDisabled, 0.7f, 0.03f);
    }

    void Enter()
    {
        // The button is greyed out for locked levels.
        if (currentWorld != null && currentWorld.IsPlayable)
        {
            GameProgress.LastLevel = currentWorld.sceneName;
            Sfx.Play(Sfx.Bank.levelEnter, 0.85f, 0.02f);
            SceneLoader.Load(currentWorld.SceneToLoad);
        }
    }
}
