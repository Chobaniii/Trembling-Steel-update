using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The keep, once every level is cleared: he runs into the hall where his heart stopped
/// in World 0, and a great black shadow waits in the middle. When he reaches it the shot
/// freezes on the two of them (black bars close in) and it speaks: it killed him there and
/// raised him as its pawn, able to respawn, to fetch the bosses' powers for it. Then the choice:
/// - Leave: he leaves the powers with it and gets his life back. He runs out of there with his
///   human heart beating (the camera pushing in on every beat), then the credits roll.
/// - Stay: the final fight, there in the hall, walled in, the camera holding still on it. The
///   first time he'd die, or once the shadow's down to half, it strikes him down; the four
///   powers burn as one and he rises with the golden blade (see PlayerPowers.BecomeGolden) to
///   finish it. Beating it, he has his last words, the credits' music coming in, then the credits.
/// </summary>
public class Reckoning : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] SpriteRenderer shadow;
    [SerializeField, Tooltip("He stops here, facing it.")] float meetX = 60f;
    [SerializeField, Tooltip("The shot of the two of them: its bottom-left corner and size, in units.")] Vector2 shotCorner, shotSize;

    [Header("Words")]
    [SerializeField, TextArea(2, 4)] string[] speech;
    [SerializeField, TextArea(2, 4)] string[] leaveReply, stayReply;
    [SerializeField, TextArea(2, 4), Tooltip("As it strikes him down.")] string[] struckDown;
    [SerializeField, TextArea(2, 4), Tooltip("As he rises, golden.")] string[] risen;
    [SerializeField, TextArea(2, 4), Tooltip("His, once it's beaten: the first in silence, the rest as the credits' music comes in.")] string[] lastWords;

    [Header("Choice")]
    [SerializeField] GameObject choices;
    [SerializeField] Button leave, stay;
    [SerializeField, Tooltip("The black bars, top and bottom, that close in on the shot.")] RectTransform[] bars;
    [SerializeField] float barHeight = 110f;

    [Header("Leaving")]
    [SerializeField, Tooltip("His three hearts, gone: he's human again.")] GameObject hearts;
    [SerializeField, Tooltip("His human heart, beating instead.")] HumanHeart humanHeart;
    [SerializeField, Tooltip("How fast he runs out, as a share of his running speed.")] float runOut = 0.6f;
    [SerializeField, Tooltip("Seconds he runs with his heart beating before the credits.")] float endingTime = 20f;

    [Header("Staying")]
    [SerializeField, Tooltip("The shadow as the final boss, switched off where it stands until he stays.")] Enemy boss;
    [SerializeField, Tooltip("The walls either side of the fight, switched on as it starts.")] GameObject walls;
    [SerializeField] AudioSource music;
    [SerializeField] AudioClip creditsMusic;
    [SerializeField, Tooltip("The fight's bottom-left corner and its width: the camera holds still on it.")] Vector2 fightCorner;
    [SerializeField] float fightWidth = 12f;
    [SerializeField, Tooltip("Covers the screen in gold as he rises.")] Image gold;
    [SerializeField, Tooltip("The four powers' bits, swirling up around him as he rises.")] Sprite[] powerBits;

    bool met, fighting, revived;
    float bossHealth;
    Button chosen;

    void Awake()
    {
        choices.SetActive(false);
        foreach (Button button in new[] { leave, stay })
            button.onClick.AddListener(() => { chosen = button; Sfx.Play(Sfx.Bank.menuConfirm, 0.8f, 0.02f); });
    }

    void Update()
    {
        float bob = Mathf.Sin(Time.time * 1.3f) * 0.06f; // it hovers, breathing
        shadow.transform.localPosition = new Vector3(shadow.transform.localPosition.x, bob, 0f);
        if (!met && player.InputEnabled && player.transform.position.x >= meetX)
            StartCoroutine(Meet());
        if (fighting && !revived && boss.Health <= bossHealth * 0.5f)
            StartCoroutine(Revive());
    }

    IEnumerator Meet()
    {
        met = true;
        player.InputEnabled = false;
        player.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
        player.GetComponent<SpriteRenderer>().flipX = false; // facing it (his art faces right)

        Camera cam = cameraFollow.GetComponent<Camera>();
        float normalSize = cam.orthographicSize;
        cameraFollow.enabled = false;
        Vector3 from = cam.transform.position;
        float size = Mathf.Max(shotSize.y, shotSize.x / cam.aspect) * 0.5f;
        var to = new Vector3(shotCorner.x + shotSize.x * 0.5f, shotCorner.y + size, from.z);
        for (float t = 0f; t < 1f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t);
            cam.transform.position = Vector3.Lerp(from, to, k);
            cam.orthographicSize = Mathf.Lerp(normalSize, size, k);
            Bars(k);
            yield return null;
        }

        yield return DialogueBox.Instance.Show(speech, releasePlayer: false);

        chosen = null;
        choices.SetActive(true);
        EventSystem.current.SetSelectedGameObject(leave.gameObject);
        while (chosen == null)
            yield return null;
        choices.SetActive(false);
        EventSystem.current.SetSelectedGameObject(null);

        if (chosen == leave)
        {
            yield return DialogueBox.Instance.Show(leaveReply, releasePlayer: false);
            hearts.SetActive(false);
            cam.orthographicSize = normalSize;
            humanHeart.gameObject.SetActive(true); // beats, pushing the camera in on each beat
            cameraFollow.enabled = true;
            player.GetComponent<SpriteRenderer>().flipX = true;
            player.ForcedMove = -runOut; // out the way he came
            yield return new WaitForSeconds(endingTime);
            SceneLoader.Load(SceneNames.Credits);
            yield break;
        }

        // He stays: the shadow takes its true shape and the fight begins, there in the hall.
        yield return DialogueBox.Instance.Show(stayReply, releasePlayer: false);
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            Bars(1f - t / 0.5f);
            yield return null;
        }
        Bars(0f);
        shadow.transform.parent.gameObject.SetActive(false);
        boss.gameObject.SetActive(true);
        bossHealth = boss.Health;
        walls.SetActive(true);
        LevelManager.Instance.Ending = LastWords;
        cam.orthographicSize = normalSize;
        cameraFollow.enabled = true;
        cameraFollow.Lock(fightCorner, fightWidth, 7.1f);
        LevelManager.Instance.TakesDeath = () =>
        {
            if (revived)
                return false;
            StartCoroutine(Revive());
            return true;
        };
        fighting = true;
        player.InputEnabled = true;
    }

    // It strikes him down; the four powers he carried burn as one and he rises with the golden blade.
    IEnumerator Revive()
    {
        revived = true;
        player.InputEnabled = false;
        player.SetFrozen(true);
        boss.Stop(float.PositiveInfinity, Color.white); // it holds, watching, till he's up
        Sfx.Play(Sfx.Bank.death, 1f, 0f);
        float falls = player.GetComponent<SpriteRenderer>().flipX ? -90f : 90f; // onto his back
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            player.transform.rotation = Quaternion.Euler(0f, 0f, falls * t / 0.5f);
            yield return null;
        }
        player.transform.rotation = Quaternion.Euler(0f, 0f, falls);
        yield return DialogueBox.Instance.Show(struckDown, releasePlayer: false);

        player.GetComponent<PlayerPowers>().BecomeGolden();
        player.GetComponent<PlayerHealth>().Refill();
        Sfx.Play(Sfx.Bank.respawn, 1f, 0f);
        for (float t = 0f; t < 1.2f; t += Time.deltaTime)
        {
            gold.color = new Color(1f, 0.84f, 0.3f, Mathf.Sin(t / 1.2f * Mathf.PI) * 0.75f);
            player.transform.rotation = Quaternion.Euler(0f, 0f, falls * (1f - Mathf.SmoothStep(0f, 1f, t / 1.2f)));
            if (Random.value < 0.4f)
            {
                var around = (Vector2)player.transform.position + new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(0f, 0.4f));
                PowerFx.Spawn(new[] { powerBits[Random.Range(0, powerBits.Length)] }, around, 1f, 0.8f, new Vector2(Random.Range(-0.3f, 0.3f), 2f));
            }
            yield return null;
        }
        gold.color = Color.clear;
        player.transform.rotation = Quaternion.identity;
        yield return DialogueBox.Instance.Show(risen, releasePlayer: false);

        player.SetFrozen(false);
        player.InputEnabled = true;
        boss.Stop(0f, Color.white); // and the fight goes on
    }

    // It's beaten: the music stops, he speaks, the credits' music comes in, he goes on.
    IEnumerator LastWords()
    {
        music.Stop();
        yield return new WaitForSeconds(1f);
        yield return DialogueBox.Instance.Show(lastWords[..1], releasePlayer: false);
        music.clip = creditsMusic;
        music.Play();
        Credits.MusicStartedAt = Time.unscaledTime; // the credits play on from here
        yield return DialogueBox.Instance.Show(lastWords[1..], releasePlayer: false);
    }

    void Bars(float shown)
    {
        foreach (RectTransform bar in bars)
            bar.sizeDelta = new Vector2(bar.sizeDelta.x, barHeight * shown);
    }
}
