using System.Linq;
using UnityEngine;

/// <summary>
/// The knight's hearts, counted in halves (6 = three hearts), and another for each castle's
/// boss he's beaten. A hit takes some away, knocks him back and leaves him blinking and safe
/// for a moment. At zero he dies, and it's back to the map (see LevelManager).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerHealth : MonoBehaviour
{
    [SerializeField, Tooltip("In half hearts: 6 = three hearts. Each boss beaten adds a heart.")]
    int maxHealth = 6;

    /// <summary>The castles' bosses: a heart for each one beaten.</summary>
    public static readonly string[] Bosses = { "ForestBoss", "IceBoss", "AirBoss", "LavaBoss" };

    [SerializeField, Tooltip("Seconds he can't be hurt again after a hit, blinking.")]
    float invulnerableTime = 1f;

    [SerializeField, Tooltip("His speed away from whatever hit him (x) and up (y).")]
    Vector2 knockback = new Vector2(4f, 5f);

    [SerializeField] PlayerController player;
    [SerializeField] SpriteRenderer spriteRenderer;

    Rigidbody2D body;
    PlayerPowers powers;
    float invulnerableUntil;

    /// <summary>Half hearts left.</summary>
    public float Health { get; private set; }
    public int MaxHealth => maxHealth;

    void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        powers = GetComponent<PlayerPowers>();
        maxHealth += 2 * Bosses.Count(GameProgress.IsCleared);
        Health = maxHealth;
    }

    void Update() => spriteRenderer.enabled = Time.time >= invulnerableUntil || Time.time * 10f % 2f < 1f;

    /// <summary>
    /// Takes this many half hearts (less behind the stone blade's shield, see PlayerPowers),
    /// unless he was just hit or can't move (dying, a text box). An enemy's hit also plays
    /// its impact (SoundBank's attack impacts, by type; -1 for none).
    /// </summary>
    public void TakeDamage(float halfHearts, Vector2 from, int impact = -1)
    {
        if (Health <= 0f || Time.time < invulnerableUntil || !player.InputEnabled)
            return;

        if (powers != null)
            halfHearts *= powers.DamageTaken;
        Health = Mathf.Max(0f, Health - halfHearts);
        invulnerableUntil = Time.time + invulnerableTime;
        if (impact >= 0)
            Sfx.PlayType(Sfx.Bank.attackImpact, impact, 0.95f);
        if (Health > 0f)
            Sfx.Play(Sfx.Bank.hurt, 0.9f, 0.03f);
        if (Health <= 0f)
            LevelManager.Instance.KillPlayer();
        else if (powers == null || !powers.NoKnockback)
            body.linearVelocity = new Vector2(Mathf.Sign(transform.position.x - from.x) * knockback.x, knockback.y);
    }

    /// <summary>Every heart back (the Reckoning's revival).</summary>
    public void Refill()
    {
        Health = maxHealth;
        invulnerableUntil = 0f;
    }
}
