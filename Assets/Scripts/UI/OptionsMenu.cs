using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Options panel with a master volume slider (saved with PlayerPrefs) and a Back
/// button. Esc also closes it.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    [SerializeField] Slider volumeSlider;
    [SerializeField] Button backButton;
    [SerializeField] InputActionReference backAction;

    /// <summary>Raised after the panel closes, so the menu can show its buttons again.</summary>
    public event Action Closed;

    float ticked;

    void Awake()
    {
        volumeSlider.onValueChanged.AddListener(value =>
        {
            GameSettings.MasterVolume = value;
            if (Mathf.Abs(value - ticked) >= 0.05f) // a tick every 5%, higher the louder
            {
                ticked = value;
                Sfx.Play(Sfx.Bank.slider[0], 0.4f, Mathf.Lerp(0.85f, 1.2f, value));
            }
        });
        backButton.onClick.AddListener(Close);
    }

    void OnEnable() => backAction.action.Enable();

    void Update()
    {
        if (backAction.action.WasPressedThisFrame())
            Close();
    }

    public void Open()
    {
        gameObject.SetActive(true);
        Sfx.Play(Sfx.Bank.optionsOpen, 0.75f, 0.02f);
        volumeSlider.SetValueWithoutNotify(ticked = GameSettings.MasterVolume);
        EventSystem.current.SetSelectedGameObject(volumeSlider.gameObject);
    }

    public void Close()
    {
        GameSettings.Save();
        Sfx.Play(Sfx.Bank.optionsClose, 0.7f, 0.02f);
        gameObject.SetActive(false);
        Closed?.Invoke();
    }
}
