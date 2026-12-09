using UnityEngine;

/// <summary>
/// A vent in the lava's ground that erupts in a column of fire every few seconds, sputtering
/// first as a warning, and hurts him while he's in it. Neighbors take turns (Phase). Needs a
/// trigger collider over the column: it's only on while it erupts.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Geyser : MonoBehaviour
{
    [SerializeField, Tooltip("Seconds from one eruption to the next.")] float period = 3f;
    [SerializeField, Tooltip("Seconds into the cycle it starts at.")] float phase;
    [SerializeField, Tooltip("Seconds it sputters before erupting.")] float warnTime = 0.7f;
    [SerializeField, Tooltip("Seconds it erupts.")] float eruptTime = 1f;
    [SerializeField] Sprite[] flames;

    Collider2D column;
    float nextFlame;
    bool wasWarning, wasErupting;

    void Awake() => column = GetComponent<Collider2D>();

    void Update()
    {
        float t = Mathf.Repeat(Time.timeSinceLevelLoad + phase, period);
        bool erupting = t > period - eruptTime, warning = !erupting && t > period - eruptTime - warnTime;
        column.enabled = erupting;
        bool heard = Mathf.Abs(Camera.main.transform.position.x - transform.position.x) < 9f; // on screen, more or less
        if (heard && warning && !wasWarning)
            Sfx.Play(Sfx.Bank.geyserWarning, 0.5f, 0.03f);
        if (heard && erupting && !wasErupting)
            Sfx.Play(Sfx.Bank.geyserEruption, 0.6f, 0.03f);
        (wasWarning, wasErupting) = (warning, erupting);
        if ((erupting || warning) && Time.time >= nextFlame)
        {
            nextFlame = Time.time + (erupting ? 0.04f : 0.15f);
            var at = (Vector2)transform.position + new Vector2(Random.Range(-0.15f, 0.15f), 0f);
            PowerFx.Spawn(flames, at, erupting ? 2.4f : 1.2f, erupting ? 0.5f : 0.3f, new Vector2(0f, erupting ? 5.5f : 1.2f));
        }
    }

    void OnTriggerStay2D(Collider2D other)
    {
        if (other.TryGetComponent(out PlayerHealth health))
            health.TakeDamage(1f, transform.position);
    }
}
