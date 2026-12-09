using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Runs one level: his death (he falls and goes up in a puff while the level carries on a few
/// seconds, then it's back to the map), reaching the goal (and saving the level as cleared),
/// the checkpoints he passes, and Esc back to the main menu. Hazards, checkpoints and the goal
/// reach it through LevelManager.Instance.
/// </summary>
public class LevelManager : MonoBehaviour
{
    public static LevelManager Instance { get; private set; }

    [SerializeField] PlayerController player;

    [SerializeField, Tooltip("The \"Level Complete!\" text. Hidden until the goal is reached.")]
    GameObject levelCompleteMessage;

    [SerializeField] InputActionReference backAction;

    [SerializeField, Tooltip("Scene to load when the level is complete.")]
    string nextScene = SceneNames.WorldMap;

    [SerializeField, Tooltip("World 0 only: his human heart, which stops at the goal instead of \"Level Complete!\", as he's cut down.")]
    HumanHeart dyingHeart;

    [Header("His death")]
    [SerializeField, Tooltip("The puff he goes up in.")] Sprite[] deathPoof;
    [SerializeField, Tooltip("Seconds the level carries on after he dies, before the map.")] float afterDeath = 3f;
    [SerializeField, Tooltip("World 0's end: the black slash that cuts him down, and its white edge.")] Sprite slash, slashEdge;

    [Header("Timings")]
    [SerializeField, Tooltip("Seconds \"Level Complete!\" stays up before the next scene loads.")]
    float levelCompleteDelay = 1.5f;

    Checkpoint activeCheckpoint;
    bool isDying;
    bool isComplete;

    void Awake()
    {
        Instance = this;
        if (levelCompleteMessage != null)
            levelCompleteMessage.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void OnEnable() => backAction.action.Enable();

    void Update()
    {
        if (backAction.action.WasPressedThisFrame() && !isDying && !isComplete)
            SceneLoader.Load(SceneNames.MainMenu);
    }

    /// <summary>
    /// Called when the player touches a checkpoint. Returns true if it's further on than the
    /// last one (Order): progress only moves forward.
    /// </summary>
    public bool TryActivateCheckpoint(Checkpoint checkpoint)
    {
        if (activeCheckpoint != null && checkpoint.Order <= activeCheckpoint.Order)
            return false;

        activeCheckpoint = checkpoint;
        Sfx.Play(Sfx.Bank.checkpoint, 0.8f, 0f);
        return true;
    }

    /// <summary>Asked first when he dies: true if it took care of his death instead (the Reckoning's revival).</summary>
    public System.Func<bool> TakesDeath { get; set; }

    /// <summary>Played instead of "Level Complete!" at the end (the Reckoning's last words), before the next scene.</summary>
    public System.Func<IEnumerator> Ending { get; set; }

    /// <summary>He dies where he stands; the level carries on a few seconds, then it's back to the map.</summary>
    public void KillPlayer()
    {
        if (isDying || isComplete || SceneLoader.Instance.IsLoading)
            return;
        if (TakesDeath != null && TakesDeath())
            return;

        StartCoroutine(DeathRoutine());
    }

    IEnumerator DeathRoutine()
    {
        isDying = true;
        Sfx.Play(Sfx.Bank.death, 1f, 0f);
        float start = Time.time;
        yield return Die();
        yield return new WaitForSeconds(afterDeath - (Time.time - start));
        SceneLoader.Load(SceneNames.WorldMap);
    }

    // His death: he drops where he stands, falls over, blinks, and goes up in a puff.
    IEnumerator Die()
    {
        player.InputEnabled = false;
        player.SetFrozen(true);
        var sprite = player.GetComponent<SpriteRenderer>();
        float falls = sprite.flipX ? -90f : 90f; // onto his back
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            player.transform.rotation = Quaternion.Euler(0f, 0f, falls * Mathf.SmoothStep(0f, 1f, t / 0.35f));
            yield return null;
        }
        player.transform.rotation = Quaternion.Euler(0f, 0f, falls);
        for (float t = 0f; t < 0.8f; t += Time.deltaTime)
        {
            sprite.color = new Color(1f, 1f, 1f, t * 12f % 2f < 1f ? 1f : 0.25f);
            yield return null;
        }
        PowerFx.Spawn(deathPoof, sprite.bounds.center, 1.3f, deathPoof.Length / 15f, framesPerSecond: 15f);
        player.gameObject.SetActive(false); // gone; the level goes on without him
    }

    /// <summary>Called by the goal: freeze the controls, show the message, then go on.</summary>
    public void CompleteLevel()
    {
        if (isComplete || isDying)
            return;

        isComplete = true;
        GameProgress.MarkCleared(gameObject.scene.name);
        StartCoroutine(CompleteRoutine());
    }

    IEnumerator CompleteRoutine()
    {
        player.InputEnabled = false;
        if (Ending != null)
        {
            yield return Ending();
        }
        else if (dyingHeart != null) // World 0's end: cut down by a black slash, his heart stops
        {
            yield return new WaitForSeconds(0.5f);
            yield return Slash();
            StartCoroutine(Die());
            yield return dyingHeart.Stop();
        }
        else
        {
            Sfx.Play(Sfx.Bank.goal, 0.9f, 0f);
            if (levelCompleteMessage != null)
                levelCompleteMessage.SetActive(true);
            yield return new WaitForSeconds(levelCompleteDelay);
        }
        SceneLoader.Load(nextScene);
    }

    // A black slash cuts across him from out of nowhere, a white edge flashing along it, and fades.
    IEnumerator Slash()
    {
        var cut = new GameObject("Slash");
        cut.transform.position = player.GetComponent<SpriteRenderer>().bounds.center;
        SpriteRenderer Layer(Sprite sprite, int order)
        {
            var layer = new GameObject(sprite.name).AddComponent<SpriteRenderer>();
            layer.transform.SetParent(cut.transform, false);
            layer.sprite = sprite;
            layer.sortingOrder = order;
            return layer;
        }
        SpriteRenderer black = Layer(slash, 30), edge = Layer(slashEdge, 31); // in front of everything
        float size = 3.2f / slash.bounds.size.x; // 3.2 units across
        Sfx.Play(Sfx.Bank.heavySwing, 1f, 0f);
        for (float t = 0f; t < 0.08f; t += Time.deltaTime) // cuts across
        {
            cut.transform.localScale = new Vector3(size * t / 0.08f, size, 1f);
            yield return null;
        }
        cut.transform.localScale = new Vector3(size, size, 1f);
        Sfx.PlayType(Sfx.Bank.attackImpact, 3, 1f);
        Sfx.Play(Sfx.Bank.hurt, 1f, 0f);
        yield return new WaitForSeconds(0.25f);
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            black.color = edge.color = new Color(1f, 1f, 1f, 1f - t / 0.5f);
            yield return null;
        }
        Destroy(cut);
    }
}
