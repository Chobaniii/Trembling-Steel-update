using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The Undertale-style text box at the bottom of the screen. Each page starts with a
/// "* " and types out letter by letter; a button press shows the rest at once, and once
/// it's all there, moves on to the next page. Everything else stands still while it's open:
/// game time stops (the box runs on real time), so no boss, shot or hazard moves till it's done.
/// DialogueTriggers in the level open it. A page starting with Boss is a boss speaking, in red.
/// </summary>
public class DialogueBox : MonoBehaviour
{
    public static DialogueBox Instance { get; private set; }

    [SerializeField, Tooltip("The box itself, hidden while it's closed.")] GameObject box;
    [SerializeField] Text text;
    [SerializeField, Tooltip("Blinks in the corner once a page is all there.")] GameObject continueMarker;
    [SerializeField] PlayerController player;
    [SerializeField, Tooltip("Any of these buttons moves the text along.")] InputActionReference[] advanceActions;
    [SerializeField, Tooltip("Letters typed per second.")] float lettersPerSecond = 30f;

    /// <summary>In front of a page: a boss says it (in red).</summary>
    public const string Boss = "@";
    static readonly Color BossColor = new Color(0.92f, 0.16f, 0.14f);

    Color color;

    public bool IsOpen => box.activeSelf;

    void Awake()
    {
        Instance = this;
        box.SetActive(false);
        color = text.color;
    }

    void OnEnable()
    {
        foreach (InputActionReference advance in advanceActions)
            advance.action.Enable();
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        if (IsOpen)
            Time.timeScale = 1f; // left mid-talk (Esc to the menu): time goes on there
    }

    /// <summary>Opens it on these pages; wait on what it returns to know when it's closed. A scene (the Reckoning) keeps his controls off after with Release Player false.</summary>
    public Coroutine Show(string[] pages, bool releasePlayer = true)
    {
        return !IsOpen && pages.Length > 0 ? StartCoroutine(Run(pages, releasePlayer)) : null;
    }

    IEnumerator Run(string[] pages, bool releasePlayer)
    {
        box.SetActive(true);
        player.InputEnabled = false;
        Time.timeScale = 0f;

        foreach (string page in pages)
        {
            bool boss = page.StartsWith(Boss);
            text.color = boss ? BossColor : color;
            string fullPage = "* " + (boss ? page.Substring(Boss.Length) : page);
            continueMarker.SetActive(false);
            yield return null; // a frame on, so the press that finished the last page doesn't count again

            for (float typed = 0f; typed < fullPage.Length && !AdvancePressed(); typed += Time.unscaledDeltaTime * lettersPerSecond)
            {
                ShowLetters(fullPage, (int)typed);
                yield return null;
            }
            ShowLetters(fullPage, fullPage.Length);

            yield return null;
            while (!AdvancePressed())
            {
                continueMarker.SetActive(Time.unscaledTime % 0.8f < 0.5f);
                yield return null;
            }
            Sfx.Play(Sfx.Bank.menuSelect, 0.5f, 0.02f);
        }

        box.SetActive(false);
        Time.timeScale = 1f;
        yield return null; // so the press that closed it doesn't also make him jump or swing
        player.InputEnabled = releasePlayer;
    }

    // The whole page is laid out from the start, with the rest invisible, so words don't
    // jump to the next line as they're typed.
    void ShowLetters(string page, int count) =>
        text.text = page.Substring(0, count) + "<color=#00000000>" + page.Substring(count) + "</color>";

    bool AdvancePressed() => advanceActions.Any(advance => advance.action.WasPressedThisFrame());
}
