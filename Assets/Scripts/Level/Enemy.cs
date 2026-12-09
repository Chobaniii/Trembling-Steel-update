using System.Linq;
using System.Collections;
using UnityEngine;

/// <summary>
/// An enemy that goes back and forth from where it's placed and hurts the knight when
/// he touches it. When he comes close it turns to him and attacks: its attack frames play,
/// and on the Strike Frame the blow lands, hurting him if he's in its reach. The wraith
/// also floats up and down. His sword hurts it: a hit cuts its attack short (the blow never
/// lands) and it reels for a moment, blinking; it dies when its Health runs out. Beating
/// a level's boss (Is Boss) plays its Finisher, which clears the level. A boss doesn't pace:
/// it faces him and comes at him, and backs off a little after each attack. Needs a trigger
/// collider. Its art faces right.
///
/// His powers (PlayerPowers) can also set it burning (a little damage every few seconds),
/// stop it (frozen, paralyzed or stunned: it can't move or attack) and lift it into the air.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Enemy : MonoBehaviour
{
    [Header("Moving")]
    [SerializeField, Tooltip("How far it goes each way from where it's placed, in units.")]
    float patrolDistance = 2f;

    [SerializeField, Tooltip("Units per second.")]
    float speed = 1f;

    [SerializeField, Tooltip("How far it floats up and down, in units. 0 to stay on the ground.")]
    float bobHeight;

    [Header("Fighting")]
    [SerializeField, Tooltip("Damage on touch and from its blow, in half hearts.")]
    int damage = 1;

    [SerializeField, Tooltip("Damage it takes before it dies: a plain swing does 1, the second swing of a double swing 2.")]
    float health = 2f;

    [SerializeField, Tooltip("Thrown or shot at him on the Strike Frame instead of a blow, from the blow's reach's center (see Projectile): the Stone Hurler's boulder, the skeleton's arrow. None for a blow.")]
    Sprite projectile;

    [SerializeField, Tooltip("0: lobbed (a boulder). More: shot straight at him this fast, in units a second (an arrow).")]
    float projectileSpeed;

    [SerializeField] float projectileScale = 1.4f;

    [SerializeField, Tooltip("A wraith: once it's all on screen and he's near, on the Strike Frame it hurls itself at him (at Projectile Speed), in its dash (its attack's frames from there, but the last) straight through where he stands, and is gone.")]
    bool hurlsItself;

    /// <summary>
    /// One way it attacks: its frames, the frame it strikes on, how near he must be, and what the
    /// strike is. A Blow hits its reach (a lunge first, if it dashes); a Shot flies straight at him
    /// (Effect's frames played through, or one picked at random, its art pointing Effect Angle
    /// degrees from right); a Lob arcs at him; Lightning strikes where he stands (and either side),
    /// a moment after the strike; a Charge is the enemy itself, flung at him (see Hurls Itself); a
    /// Through flies straight across at him (Effect Speed), taking off on the strike frame (its frames
    /// from there loop), through him and out past its ground and the walls, and back in from the
    /// other side (the harpy); an Element is one of the Shadow Man's powers (see ShadowElements).
    /// </summary>
    [System.Serializable]
    public class Move
    {
        public Sprite[] frames;
        public float framesPerSecond = 10f;
        [Tooltip("The frame (from 0) it strikes on.")] public int strikeFrame = 3;
        [Tooltip("How near he must be, sideways, for it to use this one.")] public float range = 1.7f;
        [Tooltip("How far it dashes in, up to the strike.")] public float lunge;
        [Tooltip("A blow's reach (center in front of it and above its feet; size), a shot's start, a bolt's width and height.")]
        public Vector2 strikeOffset = new Vector2(0.9f, 0.8f), strikeSize = new Vector2(1.6f, 1.4f);
        public Kind kind;
        public Sprite[] effect;
        [Tooltip("A shot: one of the effect's sprites, picked at random, instead of playing them through.")] public bool pickOne;
        public float effectScale = 1f, effectSpeed = 7f, effectAngle;
        [Tooltip("Its sounds' type (see Attack Sound).")] public int sound;
    }

    public enum Kind { Blow, Shot, Lob, Lightning, Charge, Through, Element }

    [SerializeField, Tooltip("A boss's attacks, picked at random among those he's in range of. None: its one attack, set above.")]
    Move[] moves;

    [SerializeField, Tooltip("A boss's death (it crumbles away), played as its finisher starts.")] Sprite[] deathFrames;

    [Header("Sounds")]
    [SerializeField, Tooltip("A wraith's: its hits, reeling and death sound spectral; otherwise armored.")] bool spectral;
    [SerializeField, Tooltip("Its attack's sounds (SoundBank): 0 armored/blade/slash, 1 wraith/club/blunt, 2 heavy/claw, 3 blade/axe/crush.")] int attackSound;
    [SerializeField, Tooltip("Plays where it dies (not a boss's: it has its finisher).")] Sprite[] deathPoof;

    [SerializeField, Tooltip("How far above or below it he can be for it to attack, in units.")]
    float attackHeight = 0.8f;

    [SerializeField, Tooltip("A boss: how close it comes to him, in units; it steps back if he comes within three quarters of it. 0: half its nearest move's reach, and it never steps back.")]
    float keepAway;

    [SerializeField, Tooltip("It attacks when he's this close, sideways, in units (and within Attack Height of it).")]
    float attackRange = 0.9f;

    [SerializeField, Tooltip("Seconds after an attack before it can attack again.")]
    float attackCooldown = 1.2f;

    [SerializeField, Tooltip("Seconds it reels after a hit: it can't move or attack.")]
    float staggerTime = 0.5f;

    [SerializeField] Sprite[] attackFrames;
    [SerializeField, Tooltip("Frames per second.")] float attackFramesPerSecond = 8f;

    [SerializeField, Tooltip("Played while it goes back and forth (the wraith's is its float). None: it glides on its drawing.")]
    Sprite[] walkFrames;
    [SerializeField, Tooltip("Frames per second.")] float walkFramesPerSecond = 8f;

    [SerializeField, Tooltip("How far it lunges forward as it attacks, up to the blow (the wraith's dash), in units.")]
    float lunge;

    [SerializeField, Tooltip("The attack frame (counting from 0) when the blow lands.")]
    int strikeFrame = 3;

    [SerializeField, Tooltip("Center of the blow's reach: how far in front of it, and how high above its feet, in units.")]
    Vector2 strikeOffset = new Vector2(0.45f, 0.4f);

    [SerializeField, Tooltip("Size of the blow's reach, in units.")]
    Vector2 strikeSize = new Vector2(0.8f, 0.7f);

    [SerializeField, Tooltip("The level's boss: beating it clears the level.")]
    bool isBoss;

    [SerializeField, Tooltip("For a boss: the finishing blow it plays as it dies. Without one, the level is simply cleared.")]
    BossFinisher finisher;

    [Header("Burning (his fire powers)")]
    [SerializeField, Tooltip("Fire can't hurt it (the ice's boss).")] bool immuneToFire;
    [SerializeField, Tooltip("Damage each tick while it burns.")] float burnDamage = 0.5f;
    [SerializeField, Tooltip("Seconds between ticks.")] float burnTick = 3f;
    [SerializeField, Tooltip("Seconds a fire burns after it was last lit.")] float burnTime = 9f;

    [SerializeField] SpriteRenderer spriteRenderer;

    Vector3 start;
    float patrolOffset;
    float patrolDirection = 1f;
    float nextAttackTime;
    float staggeredUntil;
    bool attacking;
    Coroutine attack;
    Sprite idleSprite;
    PlayerHealth target;

    float burningUntil, nextBurnTick;
    float stoppedUntil;
    Color stoppedTint = Color.white;
    float liftedUntil, liftHeight, lift;

    public bool IsBoss => isBoss;
    public float Health => health;

    /// <summary>The share of each hit it takes (less while the Shadow Man's stone is on him).</summary>
    public float DamageTaken { get; set; } = 1f;

    /// <summary>Its color when nothing else is on it (the stone's grey).</summary>
    public Color Tint { get; set; } = Color.white;
    public bool Spectral => spectral;
    float nextBossStagger;

    void Start()
    {
        start = transform.position;
        idleSprite = spriteRenderer.sprite;
        if (moves == null || moves.Length == 0) // its one attack
            moves = new[]
            {
                new Move
                {
                    frames = attackFrames, framesPerSecond = attackFramesPerSecond, strikeFrame = strikeFrame, range = attackRange, lunge = lunge,
                    strikeOffset = strikeOffset, strikeSize = strikeSize, sound = attackSound,
                    kind = hurlsItself ? Kind.Charge : projectile == null ? Kind.Blow : projectileSpeed > 0f ? Kind.Shot : Kind.Lob,
                    effect = hurlsItself ? attackFrames[strikeFrame..^1] : projectile != null ? new[] { projectile } : null, // (a wraith's last frame pulls up)
                    effectScale = projectileScale, effectSpeed = projectileSpeed,
                },
            };
        GameObject player = GameObject.FindWithTag("Player");
        if (player != null)
            target = player.GetComponent<PlayerHealth>();
    }

    void Update()
    {
        UpdateStatus();
        if (!enabled || attacking || Time.time < staggeredUntil || Time.time < stoppedUntil)
            return;

        if (target != null && Time.time >= nextAttackTime && Mathf.Abs(target.transform.position.y - start.y) < attackHeight && (!hurlsItself || AllOnScreen()))
        {
            float away = Mathf.Abs(target.transform.position.x - transform.position.x);
            Move[] near = moves.Where(move => away < move.range).ToArray();
            if (near.Length > 0)
            {
                attack = StartCoroutine(Attack(Mathf.Sign(target.transform.position.x - transform.position.x), near[Random.Range(0, near.Length)]));
                return;
            }
        }

        bool walking = true;
        if (isBoss && target != null) // a boss comes at him, to Keep Away, and backs off after an attack or when he crowds it, within its ground
        {
            float toward = target.transform.position.x - transform.position.x;
            bool backingOff = Time.time < nextAttackTime - attackCooldown * 0.3f || Mathf.Abs(toward) < keepAway * 0.75f;
            patrolDirection = Mathf.Sign(toward) * (backingOff ? -1f : 1f);
            float near = keepAway > 0f ? keepAway : moves.Min(move => move.range) * 0.5f;
            walking = (backingOff || Mathf.Abs(toward) > near)
                      && (Mathf.Abs(patrolOffset) < patrolDistance || Mathf.Sign(patrolOffset) != patrolDirection); // (back in, if a dive left it outside)
        }
        if (walkFrames != null && walkFrames.Length > 0) // standing, it stands still (a flyer keeps flapping)
            spriteRenderer.sprite = walking || bobHeight > 0f ? walkFrames[(int)(Time.time * walkFramesPerSecond) % walkFrames.Length] : idleSprite;
        spriteRenderer.flipX = patrolDirection < 0f;
        if (!walking)
            return;
        float next = patrolOffset + patrolDirection * speed * Time.deltaTime;
        if (Mathf.Abs(next) >= patrolDistance && Mathf.Abs(next) > Mathf.Abs(patrolOffset)) // the end of its ground: it turns back
        {
            next = Mathf.Clamp(next, -patrolDistance, patrolDistance);
            patrolDirection = -patrolDirection;
        }
        patrolOffset = next;
        transform.position = new Vector3(start.x + patrolOffset, transform.position.y, start.z);
    }

    // Burning ticks, how high it's lifted, and its color while something is on it.
    void UpdateStatus()
    {
        lift = Mathf.MoveTowards(lift, Time.time < liftedUntil ? liftHeight : 0f, 4f * Time.deltaTime);
        transform.position = new Vector3(transform.position.x, start.y + Mathf.Sin(Time.timeSinceLevelLoad * 2f) * bobHeight + lift, start.z);

        bool burning = Time.time < burningUntil;
        Color tint = Tint;
        if (Time.time < stoppedUntil)
            tint = stoppedTint;
        else if (burning)
            tint = Time.time * 8f % 2f < 1f ? new Color(1f, 0.55f, 0.4f) : new Color(1f, 0.8f, 0.6f);
        spriteRenderer.color = tint;

        if (burning && Time.time >= nextBurnTick)
        {
            nextBurnTick = Time.time + burnTick;
            Hurt(burnDamage);
        }
    }

    IEnumerator Attack(float direction, Move move)
    {
        attacking = true;
        spriteRenderer.flipX = direction < 0f;
        Sfx.PlayType(Sfx.Bank.attackPrep, move.sound);
        if (move.kind == Kind.Through)
            yield return Through(direction, move);
        else for (int frame = 0; frame < move.frames.Length; frame++)
        {
            spriteRenderer.sprite = move.frames[frame];
            if (frame <= move.strikeFrame && move.lunge > 0f) // dashing in, as far as it may go, stopping where its blow lands on him
            {
                float stop = target.transform.position.x - direction * move.strikeOffset.x - start.x;
                float next = patrolOffset + direction * move.lunge / (move.strikeFrame + 1);
                next = direction > 0f ? Mathf.Min(next, Mathf.Max(patrolOffset, stop)) : Mathf.Max(next, Mathf.Min(patrolOffset, stop));
                patrolOffset = Mathf.Clamp(next, -patrolDistance, patrolDistance);
                transform.position = new Vector3(start.x + patrolOffset, transform.position.y, start.z);
            }
            if (frame == move.strikeFrame)
            {
                Sfx.PlayType(Sfx.Bank.attackSwing, move.sound);
                Strike(direction, move);
            }
            yield return new WaitForSeconds(1f / move.framesPerSecond);
        }
        spriteRenderer.sprite = idleSprite;
        nextAttackTime = Time.time + attackCooldown;
        attacking = false;
    }

    // Straight across at him (the harpy's dive): it takes off on the strike frame, through him (its
    // touch hurts him) and on out past its ground and the walls, round out of sight, and back in
    // from the other side to the far end of its ground.
    IEnumerator Through(float direction, Move move)
    {
        float edge = patrolDistance + 6f;
        bool flying = false, round = false;
        for (float t = 0f; ; t += Time.deltaTime)
        {
            int frame = (int)(t * move.framesPerSecond), loop = move.frames.Length - move.strikeFrame;
            spriteRenderer.sprite = move.frames[frame <= move.strikeFrame ? frame : move.strikeFrame + (frame - move.strikeFrame) % loop];
            if (frame >= move.strikeFrame)
            {
                if (!flying)
                    Sfx.PlayType(Sfx.Bank.attackSwing, move.sound);
                flying = true;
                patrolOffset += direction * move.effectSpeed * Time.deltaTime;
                if (Mathf.Abs(patrolOffset) > edge)
                {
                    patrolOffset = -Mathf.Sign(patrolOffset) * edge;
                    round = true;
                }
                else if (round && Mathf.Abs(patrolOffset) <= patrolDistance)
                    break;
                transform.position = new Vector3(start.x + patrolOffset, transform.position.y, start.z);
            }
            yield return null;
        }
    }

    // All of it on screen: a wraith doesn't fly at him from out of sight. (Its drawn outline:
    // the renderer's bounds are the whole 1600x900 canvas.)
    bool AllOnScreen()
    {
        Camera cam = Camera.main;
        float flip = spriteRenderer.flipX ? -1f : 1f;
        return spriteRenderer.sprite.vertices.All(corner =>
        {
            Vector3 seen = cam.WorldToViewportPoint(transform.TransformPoint(new Vector2(corner.x * flip, corner.y)));
            return seen.x >= 0f && seen.x <= 1f && seen.y >= 0f && seen.y <= 1f;
        });
    }

    void Strike(float direction, Move move)
    {
        Vector2 from = StrikeCenter(direction, move.strikeOffset), at = (Vector2)target.transform.position + Vector2.up * 0.4f;
        switch (move.kind)
        {
            case Kind.Shot:
                Sprite[] look = move.pickOne ? new[] { move.effect[Random.Range(0, move.effect.Length)] } : move.effect;
                Projectile.Shoot(look, move.effectScale, from, at, damage, move.sound, move.effectSpeed, move.effectAngle);
                break;
            case Kind.Lob:
                Projectile.Throw(move.effect, move.effectScale, from, at, damage, move.sound);
                break;
            case Kind.Charge: // it becomes its own projectile, its hit box its body's
                Projectile self = Projectile.Shoot(move.effect, 1f, transform.position, target.transform.position, damage, move.sound, move.effectSpeed, upright: true);
                var body = (BoxCollider2D)GetComponent<Collider2D>();
                var hitBox = self.GetComponent<CircleCollider2D>();
                (hitBox.offset, hitBox.radius) = (body.offset, Mathf.Max(body.size.x, body.size.y) * 0.5f);
                Destroy(gameObject);
                break;
            case Kind.Lightning:
                StartCoroutine(Lightning(move)); // not cut short if it reels: the bolts are already called
                break;
            case Kind.Element:
                GetComponent<ShadowElements>().Cast(this, target, direction, from, damage, move.sound);
                break;
            default:
                foreach (Collider2D hit in Physics2D.OverlapBoxAll(from, move.strikeSize, 0f))
                {
                    if (hit.TryGetComponent(out PlayerHealth health))
                        health.TakeDamage(damage, transform.position, move.sound);
                }
                break;
        }
    }

    // Three bolts down on the ground where he stands and either side, one after another; each
    // forms for a moment (time to get out from under it) then hits.
    IEnumerator Lightning(Move move)
    {
        float x = target.transform.position.x;
        foreach (float side in new[] { 0f, -1.6f, 1.6f })
        {
            RaycastHit2D ground = Physics2D.Raycast(new Vector2(x + side, target.transform.position.y + 0.5f), Vector2.down, 10f, LayerMask.GetMask("Ground"));
            Vector2 at = ground.collider != null ? ground.point : new Vector2(x + side, start.y);
            PowerFx.Spawn(move.effect, at, move.effectScale, move.effect.Length / 12f, framesPerSecond: 12f);
            yield return new WaitForSeconds(0.3f);
            foreach (Collider2D hit in Physics2D.OverlapBoxAll(at + Vector2.up * move.strikeSize.y * 0.5f, move.strikeSize, 0f))
            {
                if (hit.TryGetComponent(out PlayerHealth health))
                    health.TakeDamage(damage, at, move.sound);
            }
            yield return new WaitForSeconds(0.1f);
        }
    }

    Vector2 StrikeCenter(float direction, Vector2 offset) => (Vector2)transform.position + new Vector2(direction * offset.x, offset.y);

    /// <summary>Struck (by his sword or a power): it reels, its attack cut short, or if that was its last hit, dies.</summary>
    public void TakeHit(float damage)
    {
        if (!Hurt(damage))
            return;
        Stop(staggerTime, Color.white);
        if (!isBoss)
            Sfx.Play(spectral ? Sfx.Bank.wraithStagger : Sfx.Bank.armorStagger, 0.8f);
        else if (Time.time >= nextBossStagger)
        {
            Sfx.Play(Sfx.Bank.bossStagger, 1f);
            nextBossStagger = Time.time + 1f;
        }
    }

    /// <summary>Sets it burning, or keeps it burning longer. Not if fire can't hurt it.</summary>
    public void Burn()
    {
        if (!enabled || immuneToFire)
            return;
        if (Time.time >= burningUntil)
            nextBurnTick = Time.time + burnTick;
        burningUntil = Time.time + burnTime;
    }

    /// <summary>
    /// It can't move or attack for this long, its attack cut short. White is a plain stagger
    /// after a hit; another tint is a freeze, paralysis or stun, shown in that color.
    /// </summary>
    public void Stop(float seconds, Color tint)
    {
        if (!enabled)
            return;
        if (attacking)
        {
            StopCoroutine(attack);
            attacking = false;
            spriteRenderer.sprite = idleSprite;
        }
        if (tint == Color.white)
        {
            staggeredUntil = Time.time + seconds;
            return;
        }
        stoppedUntil = Mathf.Max(stoppedUntil, Time.time + seconds);
        stoppedTint = tint;
    }

    /// <summary>Lifts it this high off its feet for a while; it can still attack up there.</summary>
    public void Lift(float height, float seconds)
    {
        liftHeight = height;
        liftedUntil = Time.time + seconds;
    }

    // Takes the damage, blinking. False if that killed it.
    bool Hurt(float amount)
    {
        if (!enabled)
            return false;
        health -= amount * DamageTaken;
        if (health <= 0f)
        {
            Die();
            return false;
        }
        StartCoroutine(Flinch());
        return true;
    }

    IEnumerator Flinch()
    {
        for (float t = 0f; t < 0.25f; t += Time.deltaTime)
        {
            spriteRenderer.enabled = t * 20f % 2f < 1f;
            yield return null;
        }
        spriteRenderer.enabled = true;
    }

    // It stops, can't hurt him any more, and blinks out.
    void Die()
    {
        StopAllCoroutines();
        GetComponent<Collider2D>().enabled = false;
        StartCoroutine(deathFrames != null && deathFrames.Length > 0 ? Crumble() : FadeAway());
        Sfx.Play(isBoss ? Sfx.Bank.bossDefeat : spectral ? Sfx.Bank.wraithDeath : Sfx.Bank.armorDeath, isBoss ? 1f : 0.9f, 0.03f);
        if (!isBoss && deathPoof != null && deathPoof.Length > 0)
            PowerFx.Spawn(deathPoof, spriteRenderer.bounds.center, 1f, deathPoof.Length / 15f, framesPerSecond: 15f);
        enabled = false; // stops it moving; the fade keeps running
        if (isBoss && finisher != null)
            finisher.Play();
        else if (isBoss && LevelManager.Instance != null)
            LevelManager.Instance.CompleteLevel();
    }

    // A boss's death frames, in real time: the finisher freezes the game around it.
    IEnumerator Crumble()
    {
        foreach (Sprite frame in deathFrames)
        {
            spriteRenderer.sprite = frame;
            yield return new WaitForSecondsRealtime(0.1f);
        }
        spriteRenderer.enabled = false;
    }

    IEnumerator FadeAway()
    {
        const float duration = 0.4f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            spriteRenderer.enabled = t * 20f % 2f < 1f;
            spriteRenderer.color = new Color(1f, 1f, 1f, 1f - t / duration);
            yield return null;
        }
        Destroy(gameObject);
    }

    // Stay, not Enter: if he's still touching it when his blinking ends, it hurts again.
    void OnTriggerStay2D(Collider2D other)
    {
        if (other.TryGetComponent(out PlayerHealth health))
            health.TakeDamage(damage, transform.position, attackSound);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        bool facingLeft = spriteRenderer != null && spriteRenderer.flipX;
        Gizmos.DrawWireCube(StrikeCenter(facingLeft ? -1f : 1f, strikeOffset), strikeSize);
    }
}
