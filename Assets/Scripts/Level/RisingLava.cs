using UnityEngine;

/// <summary>
/// The lava stages' lava. Every few seconds it bubbles up as a warning, rises over the low
/// ground, holds, then sinks back below it. Caught in it, he dies: when it rises he has to be
/// up on something higher (the rocks). Its rhythm starts when he can first move.
/// </summary>
public class RisingLava : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [SerializeField, Tooltip("Seconds from one rise to the next.")] float period = 5f;
    [SerializeField, Tooltip("Its top while it's down (below the view), and when it's up.")] float lowY = -1.4f, highY = 1.2f;
    [SerializeField, Tooltip("Seconds it bubbles before rising.")] float warnTime = 1f;
    [SerializeField] float riseTime = 0.8f, holdTime = 1.4f, fallTime = 0.8f;
    [SerializeField, Tooltip("Rising from the bottom of the screen while it bubbles.")] Sprite[] bubbles;

    float started = -1f, nextBubble;
    int lastStage; // 0 down, 1 bubbling, 2 rising or up, 3 sinking: each change has its sound

    void Update()
    {
        if (started < 0f)
        {
            if (!player.InputEnabled)
                return;
            started = Time.time;
        }

        float t = Mathf.Repeat(Time.time - started, period), rises = period - riseTime - holdTime - fallTime;
        float up = t < rises ? 0f
                 : t < rises + riseTime ? Mathf.SmoothStep(0f, 1f, (t - rises) / riseTime)
                 : t < rises + riseTime + holdTime ? 1f
                 : Mathf.SmoothStep(1f, 0f, (t - rises - riseTime - holdTime) / fallTime);
        transform.position = new Vector3(transform.position.x, Mathf.Lerp(lowY, highY, up), transform.position.z);
        int stage = t < rises - warnTime ? 0 : t < rises ? 1 : t < rises + riseTime + holdTime ? 2 : 3;
        if (stage != lastStage && stage > 0)
            Sfx.Play(stage == 1 ? Sfx.Bank.lavaWarning : stage == 2 ? Sfx.Bank.lavaRise : Sfx.Bank.lavaSink, 0.6f, 0.02f);
        lastStage = stage;

        if (t >= rises - warnTime && t < rises && Time.time >= nextBubble)
        {
            nextBubble = Time.time + 0.05f;
            var at = new Vector2(player.transform.position.x + Random.Range(-5f, 5f), -0.75f);
            PowerFx.Spawn(bubbles, at, Random.Range(1f, 1.8f), 0.5f, new Vector2(0f, Random.Range(1.5f, 3f)));
        }

        if (player.InputEnabled && player.transform.position.y < transform.position.y - 0.15f)
            LevelManager.Instance.KillPlayer();
    }
}
