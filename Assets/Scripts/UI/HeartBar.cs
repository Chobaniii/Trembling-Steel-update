using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The knight's hearts in the top-left corner: full, half or empty, as many as he has (one
/// more for each boss beaten; the rest stay hidden). At the start of the level (once its
/// opening is over and he can move) they appear one at a time.
/// </summary>
public class HeartBar : MonoBehaviour
{
    [SerializeField] PlayerHealth health;
    [SerializeField, Tooltip("One per heart he could have, left to right.")] Image[] hearts;
    [SerializeField] Sprite full, half, empty;
    [SerializeField, Tooltip("Seconds between the hearts appearing at the start.")] float appearDelay = 0.35f;

    IEnumerator Start()
    {
        foreach (Image heart in hearts)
            heart.enabled = false;
        hearts = hearts.Take(health.MaxHealth / 2).ToArray();

        var player = health.GetComponent<PlayerController>();
        while (!player.InputEnabled) // the level's opening (see LevelIntro)
            yield return null;

        foreach (Image heart in hearts)
        {
            yield return new WaitForSeconds(appearDelay);
            heart.enabled = true;
        }
    }

    void Update()
    {
        for (int i = 0; i < hearts.Length; i++)
        {
            float left = health.Health - i * 2; // half hearts left for this one (a part of one shows as a half)
            hearts[i].sprite = left > 1f ? full : left > 0f ? half : empty;
        }
    }
}
