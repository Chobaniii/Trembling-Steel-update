using System.Collections;
using UnityEngine;

/// <summary>
/// A boss castle's shut doors. When his sword strikes them (PlayerController) the screen goes
/// black and he's inside, in the arena, with the camera holding still on all of it so he and
/// the boss are always both in view. The boss has its words with him (held, facing him), then
/// the fight starts.
/// </summary>
public class BossGate : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] Enemy boss;
    [SerializeField, TextArea(1, 3), Tooltip("Said before the fight: the boss's lines start with DialogueBox.Boss (@), in red.")] string[] words;
    [SerializeField, Tooltip("Where he stands inside.")] Vector2 arenaStart;
    [SerializeField, Tooltip("Bottom-left corner of what the camera shows inside.")] Vector2 arenaCorner;
    [SerializeField, Tooltip("The arena's width: the camera zooms out to show all of it.")] float arenaWidth = 12f;
    [SerializeField, Tooltip("How high above the corner the arena's art goes: the camera never zooms out past it (a narrow window pans instead).")]
    float arenaHeight = 7.1f;
    [SerializeField, Tooltip("Seconds to fade to black, and again to fade back in.")] float fadeTime = 0.3f;
    [SerializeField, Tooltip("Seconds the screen stays black.")] float blackTime = 0.4f;

    bool opened;

    public void Open()
    {
        if (opened || !player.InputEnabled)
            return;
        opened = true;
        Sfx.Play(Sfx.Bank.doorHit, 0.9f);
        player.Footing = PlayerController.Surface.Castle; // inside, on its floor
        StartCoroutine(Enter());
    }

    IEnumerator Enter()
    {
        player.InputEnabled = false;
        player.SetFrozen(true);
        yield return SceneLoader.Instance.FadeTo(1f, fadeTime);

        player.Respawn(arenaStart);
        boss.GetComponent<SpriteRenderer>().flipX = arenaStart.x < boss.transform.position.x; // facing him
        boss.Stop(float.PositiveInfinity, Color.white); // it waits while they talk, however long
        cameraFollow.Lock(arenaCorner, arenaWidth, arenaHeight);
        player.SetFrozen(false);
        yield return new WaitForSeconds(blackTime);

        yield return SceneLoader.Instance.FadeTo(0f, fadeTime);
        yield return DialogueBox.Instance.Show(words);
        player.InputEnabled = true;
        boss.Stop(0f, Color.white); // and the fight starts
    }
}
