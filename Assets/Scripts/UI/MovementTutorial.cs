using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// World 0's controls tutorial: one prompt at a time (move right, move left, jump, attack),
/// its keys pressing down and up, until the player does what it shows. Prompts wait while
/// he can't move (a text box is open).
/// </summary>
public class MovementTutorial : MonoBehaviour
{
    [System.Serializable]
    class Step
    {
        [Tooltip("The keys and caption to show.")] public GameObject prompt;
        public InputActionReference action;
        [Tooltip("For Move: 1 = right, -1 = left. 0 for a button (Jump, Attack).")] public float moveDirection;
    }

    [SerializeField, Tooltip("Shown in this order.")] Step[] steps;
    [SerializeField] PlayerController player;
    [SerializeField, Tooltip("Keycap sprites: up, and pressed down.")] Sprite keyUp, keyDown;
    [SerializeField, Tooltip("How far a key's letter moves down and right when it's pressed, in canvas units.")] float pressDepth = 16f;
    [SerializeField, Tooltip("Seconds between presses of the keys.")] float pressEvery = 0.9f;
    [SerializeField] float pauseBetweenSteps = 0.6f;

    IEnumerator Start()
    {
        foreach (Step step in steps)
            step.prompt.SetActive(false);

        foreach (Step step in steps)
        {
            step.action.action.Enable();
            yield return new WaitForSeconds(pauseBetweenSteps);
            while (true)
            {
                step.prompt.SetActive(player.InputEnabled);
                if (player.InputEnabled && Done(step))
                    break;
                ShowPressed(step.prompt, Time.time % pressEvery < pressEvery * 0.35f);
                yield return null;
            }
            step.prompt.SetActive(false);
        }
    }

    static bool Done(Step step) => step.moveDirection == 0f
        ? step.action.action.WasPressedThisFrame()
        : step.action.action.ReadValue<Vector2>().x * step.moveDirection > 0.5f;

    // Swaps each key to its up or pressed sprite, and moves its letter with the key's face.
    void ShowPressed(GameObject prompt, bool pressed)
    {
        foreach (Image key in prompt.GetComponentsInChildren<Image>())
        {
            if (key.sprite != (pressed ? keyUp : keyDown))
                continue; // not a key, or already showing that
            key.sprite = pressed ? keyDown : keyUp;
            ((RectTransform)key.transform.GetChild(0)).anchoredPosition += (pressed ? 1f : -1f) * new Vector2(pressDepth, -pressDepth);
        }
    }
}
