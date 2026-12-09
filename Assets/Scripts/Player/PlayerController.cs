using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Side-scroller movement on a Rigidbody2D: run left/right and jump, with
/// coyote time, jump buffering and variable jump height. And attack: one swing, still
/// free to move. Standing, a second press during it makes it a double swing: he's rooted
/// to the spot until it's over, and the second swing does double damage. Running or in
/// the air it's one swing only, and he keeps control. Each swing hits each enemy in front of him once.
///
/// Input is read in Update (every frame) and applied to physics in FixedUpdate.
/// The sprite's pivot is at his feet, so transform.position is where he stands.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] InputActionReference moveAction;
    [SerializeField] InputActionReference jumpAction;
    [SerializeField] InputActionReference attackAction;

    [Header("Running")]
    [SerializeField, Tooltip("Top running speed, in units per second.")]
    float moveSpeed = 4.5f;

    [SerializeField, Tooltip("How fast he speeds up (units/s²).")]
    float acceleration = 70f;

    [SerializeField, Tooltip("How fast he slows down when you let go (units/s²).")]
    float deceleration = 80f;

    [SerializeField, Range(0f, 1f), Tooltip("Share of acceleration/deceleration he keeps in the air. 1 = full control.")]
    float airControl = 0.8f;

    [Header("Jumping")]
    [SerializeField, Tooltip("Height of a full jump (button held), in units. Approximate: the physics step shaves a little off.")]
    float jumpHeight = 2.6f;

    [SerializeField, Tooltip("Gravity multiplier while going up. Higher = faster, snappier jump.")]
    float gravityScale = 5.5f;

    [SerializeField, Tooltip("Extra gravity multiplier while falling, so falls feel less floaty.")]
    float fallGravityMultiplier = 1.6f;

    [SerializeField, Tooltip("Fastest he can fall, in units per second.")]
    float maxFallSpeed = 18f;

    [SerializeField, Range(0f, 1f), Tooltip("Upward speed is multiplied by this when jump is released early. Lower = shorter short hops.")]
    float jumpCutMultiplier = 0.45f;

    [SerializeField, Tooltip("Seconds after running off a ledge during which jump still works.")]
    float coyoteTime = 0.1f;

    [SerializeField, Tooltip("Seconds a jump press is remembered before landing.")]
    float jumpBufferTime = 0.1f;

    [Header("Attacking")]
    [SerializeField, Tooltip("Center of the area his swing reaches: how far in front of him, and how high above his feet, in units.")]
    Vector2 attackReachOffset = new Vector2(0.45f, 0.45f);

    [SerializeField, Tooltip("Size of the area his swing reaches, in units.")]
    Vector2 attackReachSize = new Vector2(0.9f, 0.9f);

    [Header("Ground check")]
    [SerializeField, Tooltip("Layers that count as ground.")]
    LayerMask groundLayers;

    [SerializeField, Tooltip("Size of the box just under his feet that looks for ground. Keep it a bit narrower than the collider.")]
    Vector2 groundCheckSize = new Vector2(0.45f, 0.1f);

    [Header("Visuals")]
    [SerializeField] SpriteRenderer spriteRenderer;
    [SerializeField] PlayerAnimation playerAnimation;

    [SerializeField, Tooltip("Tick if the art faces right when it isn't flipped.")]
    bool artFacesRight = true;

    Rigidbody2D body;
    PlayerPowers powers; // the bosses' powers, if he has any (they change his speed, jump and sword)
    float horizontalInput;  // -1, 0 or 1
    bool jumpHeld;
    bool isGrounded;
    float leftGroundAt, fastestFall; // since when he's been in the air, and how fast he's fallen (his landing's sound)

    /// <summary>What he walks on, for his steps' and landings' sounds (the level's; ice wherever it's Slippery).</summary>
    public enum Surface { Stone, Grass, Ice, Castle, Lava, Cloud }

    [SerializeField, Tooltip("What this level's ground sounds like under his feet.")] Surface surface;

    public Surface Footing { get => surface; set => surface = value; }
    Collider2D ground; // what he's standing on (its grip, see Slippery)
    bool thrown;       // by a gust (see Throw): his running doesn't steer him until he lands
    bool wasSliding;   // on ice (see FixedUpdate), for its sound
    float nextSlide;
    bool isJumping;         // from takeoff until he starts falling; lets a jump be cut short
    float lastGroundedTime = float.NegativeInfinity;
    float lastJumpPressedTime = float.NegativeInfinity;
    float attackDirection;    // -1 left, 1 right: the way he faced when the attack began
    readonly HashSet<Enemy> struck = new HashSet<Enemy>(); // already hit by this swing
    bool strikingWithSecondSwing;

    /// <summary>When false, the player ignores the controls (death, level complete, ...).</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>While his controls are off: run this way on his own (-1 left, 1 right; less is slower), as in the Reckoning's ending.</summary>
    public float ForcedMove { get; set; }

    void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        powers = GetComponent<PlayerPowers>();
        body.gravityScale = gravityScale;
        if (playerAnimation != null)
            playerAnimation.Stepped += Step;
    }

    // A footstep in his run (see PlayerAnimation), on what he's on; every other one his drawn blade rattles too.
    int steps;
    void Step()
    {
        SoundBank bank = Sfx.Bank;
        bool onIce = ground != null && ground.TryGetComponent(out Slippery _);
        AudioClip[] clips = onIce ? bank.stepIce : surface switch
        {
            Surface.Grass => bank.stepGrass, Surface.Ice => bank.stepIce, Surface.Castle => bank.stepCastle,
            Surface.Lava => bank.stepLava, Surface.Cloud => bank.stepCloud, _ => bank.stepStone,
        };
        Sfx.Play(clips, 0.85f);
        if (powers != null && powers.BladeOut && ++steps % 2 == 0 && Random.value > 0.25f)
            Sfx.Play(bank.swordRun, Random.Range(0.4f, 0.6f), 0.05f);
    }


    void OnEnable()
    {
        // The actions live in a shared asset, so they're enabled here and simply left on.
        moveAction.action.Enable();
        jumpAction.action.Enable();
        attackAction.action.Enable();
    }

    void Update()
    {
        if (playerAnimation != null)
        {
            playerAnimation.IsRunning = isGrounded && Mathf.Abs(body.linearVelocity.x) > 0.5f;
            playerAnimation.IsAirborne = !isGrounded;
            playerAnimation.VerticalSpeed = body.linearVelocity.y;
            playerAnimation.HorizontalSpeed = body.linearVelocity.x;
        }

        if (!InputEnabled)
        {
            horizontalInput = ForcedMove;
            jumpHeld = false;
            return;
        }

        // Treat the stick like a d-pad: platformers feel best at full speed.
        float x = moveAction.action.ReadValue<Vector2>().x;
        horizontalInput = Mathf.Abs(x) < 0.2f ? 0f : Mathf.Sign(x);

        jumpHeld = jumpAction.action.IsPressed();
        if (jumpAction.action.WasPressedThisFrame())
            lastJumpPressedTime = Time.time; // jump buffering: remember when it was pressed

        bool attacking = playerAnimation != null && playerAnimation.IsAttacking;
        if (attackAction.action.WasPressedThisFrame() && playerAnimation != null)
        {
            if (attacking)
            {
                bool before = playerAnimation.IsDoubleSwing;
                playerAnimation.PlaySecondSwing(); // only the standing attack has one
                if (!before && playerAnimation.IsDoubleSwing)
                    Sfx.Play(Sfx.Bank.heavySwing, 0.9f);
            }
            else
            {
                attackDirection = spriteRenderer.flipX == artFacesRight ? -1f : 1f;
                if (!isGrounded)
                    playerAnimation.PlayJumpingAttack();
                else if (horizontalInput != 0f)
                    playerAnimation.PlayRunningAttack();
                else
                    playerAnimation.PlayAttack();
                Sfx.Play(Sfx.Bank.swing, 0.8f);
                if (powers != null)
                    powers.OnSwing();
                struck.Clear();
                strikingWithSecondSwing = false;
                attacking = true;
            }
        }

        // He keeps facing the same way until an attack is over.
        if (horizontalInput != 0f && spriteRenderer != null && !attacking)
            spriteRenderer.flipX = artFacesRight ? horizontalInput < 0f : horizontalInput > 0f;
    }

    void FixedUpdate()
    {
        Vector2 velocity = body.linearVelocity;

        // Only count ground when not moving upward, so the frame right after
        // takeoff (feet still touching) doesn't refill coyote time.
        bool wasGrounded = isGrounded;
        isGrounded = velocity.y <= 0.01f && CheckGround();
        if (!isGrounded)
            fastestFall = Mathf.Max(fastestFall, -velocity.y);
        if (wasGrounded && !isGrounded)
        {
            leftGroundAt = Time.time;
            if (powers != null && powers.BladeOut)
                Sfx.Play(Sfx.Bank.swordAir, 0.5f, 0.05f);
        }
        else if (!wasGrounded && isGrounded && Time.time - leftGroundAt > 0.15f) // he lands
        {
            bool onIce = surface == Surface.Ice || ground.TryGetComponent(out Slippery _);
            if (onIce)
                Sfx.Play(Sfx.Bank.landIce, 0.8f);
            else if (fastestFall > 12f)
                Sfx.Play(Sfx.Bank.landHeavy, 1f, 0.04f);
            else
                Sfx.Play(Sfx.Bank.land, 0.7f + 0.3f * Mathf.Clamp01(fastestFall / 12f), 0.05f);
            fastestFall = 0f;
        }
        if (isGrounded)
        {
            lastGroundedTime = Time.time;
            isJumping = false;
            thrown = false;
        }

        // Jump if the button was pressed recently (buffer) and he was on the
        // ground recently (coyote time). Both are simple timestamps.
        // The double swing roots him to the spot: no running, no jumping.
        bool rooted = playerAnimation != null && playerAnimation.IsDoubleSwing;

        bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime && !rooted;
        if (jumpBuffered && canJump)
        {
            velocity.y = JumpVelocity();
            Sfx.Play(isGrounded ? Sfx.Bank.jump : Sfx.Bank.jumpShort, 0.85f, 0.03f); // short: a jump just off a ledge (coyote time)
            isJumping = true;
            // Use up both timers so one press can't cause two jumps.
            lastJumpPressedTime = float.NegativeInfinity;
            lastGroundedTime = float.NegativeInfinity;
        }

        // Variable jump height: letting go while still rising cuts the upward speed.
        if (isJumping && !jumpHeld && velocity.y > 0f)
        {
            velocity.y *= jumpCutMultiplier;
            isJumping = false;
        }

        if (velocity.y <= 0f)
            isJumping = false;

        // Run: move the current speed toward the target speed.
        float targetSpeed = horizontalInput * moveSpeed * (powers != null ? powers.SpeedMultiplier : 1f);
        float rate = targetSpeed != 0f ? acceleration : deceleration;
        rate *= isGrounded ? (ground.TryGetComponent(out Slippery ice) ? ice.Traction : 1f) : airControl;
        if (!thrown)
            velocity.x = Mathf.MoveTowards(velocity.x, targetSpeed, rate * Time.fixedDeltaTime);
        bool sliding = isGrounded && Mathf.Abs(velocity.x) > 2f && targetSpeed * velocity.x <= 0f && ground.TryGetComponent(out Slippery _); // on ice, not running the way he's going
        if (sliding && !wasSliding && Time.time >= nextSlide)
        {
            Sfx.Play(Sfx.Bank.iceSlide, 0.6f);
            nextSlide = Time.time + 0.4f;
        }
        wasSliding = sliding;

        if (rooted)
            velocity.x = 0f;
        if (playerAnimation != null && playerAnimation.IsAttacking)
            StrikeEnemies();

        // Heavier gravity on the way down, and a cap on fall speed.
        body.gravityScale = velocity.y < 0f ? gravityScale * fallGravityMultiplier : gravityScale;
        velocity.y = Mathf.Max(velocity.y, -maxFallSpeed);

        body.linearVelocity = velocity;
    }

    // Starting speed needed to reach jumpHeight under the rising gravity: v = sqrt(2gh).
    float JumpVelocity()
    {
        float gravity = Mathf.Abs(Physics2D.gravity.y) * gravityScale;
        return Mathf.Sqrt(2f * gravity * jumpHeight * (powers != null ? powers.JumpMultiplier : 1f));
    }

    // Each swing hits each enemy once: 1 damage, or 2 for the double swing's second, times
    // the blade's (see PlayerPowers).
    void StrikeEnemies()
    {
        if (playerAnimation.InSecondSwing != strikingWithSecondSwing)
        {
            strikingWithSecondSwing = playerAnimation.InSecondSwing;
            struck.Clear();
        }

        foreach (Collider2D hit in Physics2D.OverlapBoxAll(AttackReachCenter(attackDirection), attackReachSize, 0f))
        {
            if (hit.TryGetComponent(out Enemy enemy) && struck.Add(enemy))
            {
                Sfx.Play(enemy.IsBoss ? Sfx.Bank.bossHit : enemy.Spectral ? Sfx.Bank.wraithHit : Sfx.Bank.armorHit, enemy.IsBoss ? 1f : 0.85f);
                enemy.TakeHit((strikingWithSecondSwing ? 2f : 1f) * (powers != null ? powers.SwordDamage : 1f));
                if (powers != null)
                    powers.OnSwordHit(enemy);
            }
            else if (hit.TryGetComponent(out BossGate gate))
            {
                gate.Open();
            }
            else if (hit.TryGetComponent(out Projectile thrown))
            {
                Sfx.Play(Sfx.Bank.boulderSmash, 0.95f);
                thrown.Smash();
            }
        }
    }

    Vector2 AttackReachCenter(float direction) => (Vector2)transform.position + new Vector2(direction * attackReachOffset.x, attackReachOffset.y);

    bool CheckGround()
    {
        // A thin box hanging just below the feet.
        Vector2 center = (Vector2)transform.position + Vector2.down * (groundCheckSize.y * 0.5f);
        ground = Physics2D.OverlapBox(center, groundCheckSize, 0f, groundLayers);
        return ground != null;
    }

    /// <summary>Stops physics on the player (used while he's dead and the screen is fading).</summary>
    public void SetFrozen(bool frozen)
    {
        body.linearVelocity = Vector2.zero;
        body.simulated = !frozen;
    }

    /// <summary>
    /// Sends him up at this speed (a mushroom, an updraft) unless he's already rising faster.
    /// A jump in progress can't be cut short after it. False if he was already faster.
    /// </summary>
    public bool Launch(float speed)
    {
        if (body.linearVelocity.y >= speed)
            return false;
        body.linearVelocity = new Vector2(body.linearVelocity.x, speed);
        isJumping = false;
        return true;
    }

    /// <summary>Throws him on this course (a gust of wind): his running can't steer him until he lands.</summary>
    public void Throw(Vector2 velocity)
    {
        body.linearVelocity = velocity;
        thrown = true;
        isJumping = false;
    }

    /// <summary>Teleports him to a spawn point with no leftover speed or queued jump.</summary>
    public void Respawn(Vector2 position)
    {
        body.position = position;
        transform.position = position;
        body.linearVelocity = Vector2.zero;
        isJumping = false;
        thrown = false;
        lastJumpPressedTime = float.NegativeInfinity;
        lastGroundedTime = float.NegativeInfinity;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(transform.position + Vector3.down * (groundCheckSize.y * 0.5f), groundCheckSize);
        Gizmos.color = Color.red;
        bool facingLeft = spriteRenderer != null && spriteRenderer.flipX == artFacesRight;
        Gizmos.DrawWireCube(AttackReachCenter(facingLeft ? -1f : 1f), attackReachSize);
    }
}
