using System.Linq;
using UnityEngine;

/// <summary>
/// Plays the knight's frame animations on a SpriteRenderer: the idle or run loop, the
/// jump (rising, at the top, falling), or one of his attacks once through when
/// PlayerController starts it. The frames are the PNGs in
/// Assets/Art/Player/&lt;animation&gt;/, in file-name order.
///
/// All three attacks are drawn as two swings: the first, a wind-up and the second, then
/// the recovery. Normally only the first plays, then the recovery; the standing attack
/// goes on into the second when PlaySecondSwing is called during it.
/// </summary>
public class PlayerAnimation : MonoBehaviour
{
    [SerializeField] SpriteRenderer spriteRenderer;

    [SerializeField] Sprite[] idleFrames;
    [SerializeField, Tooltip("Frames per second.")] float idleFramesPerSecond = 10f;

    [SerializeField] Sprite[] runFrames;
    [SerializeField, Tooltip("Units he moves per frame, so his feet keep pace with the ground at any speed (16 frames a second at his full 4.5).")]
    float runUnitsPerFrame = 0.28f;

    [SerializeField, Tooltip("Rising, at the top, falling.")] Sprite[] jumpFrames;
    [SerializeField, Tooltip("Slower than this (units per second, up or down) shows the top-of-the-jump frame.")]
    float jumpTopSpeed = 2f;

    [SerializeField] Sprite[] attackFrames;
    [SerializeField, Tooltip("Frames per second.")] float attackFramesPerSecond = 10f;

    [SerializeField] Sprite[] runningAttackFrames;
    [SerializeField, Tooltip("Frames per second.")] float runningAttackFramesPerSecond = 10f;

    [SerializeField] Sprite[] jumpingAttackFrames;
    [SerializeField, Tooltip("Frames per second.")] float jumpingAttackFramesPerSecond = 12f;

    [SerializeField, Tooltip("Frame (counting from 0) where the attacks' wind-up for the second swing starts.")]
    int secondSwingStart = 2;

    [SerializeField, Tooltip("Frame where the standing and running attacks' recovery starts, after both swings.")]
    int recoveryStart = 6;

    [SerializeField, Tooltip("Frame where the jumping attack's recovery starts (its wind-up is one frame shorter).")]
    int jumpingAttackRecoveryStart = 5;

    Sprite[] playingFrames; // the attack being played, if any
    float playingFramesPerSecond;
    float playingStartTime;
    bool playingStandingAttack;
    /// <summary>All his frames with one power's blade out (see PlayerPowers): the blade in its color, the slash trail its element.</summary>
    [System.Serializable]
    public class Skin { public Sprite[] idle, run, jump, attack, runningAttack, jumpingAttack; }

    [SerializeField, Tooltip("His frames with each power's blade out, in PlayerPowers.Power order (fire, ice, storm: the wind's, stone), then the golden blade's.")]
    Skin[] bladeSkins;

    Skin plain; // his own, kept while a blade's are shown
    bool doubleSwing;

    // Set by PlayerController every frame.
    public bool IsRunning { get; set; }      // moving along the ground
    public bool IsAirborne { get; set; }
    public float VerticalSpeed { get; set; } // units per second, up is positive
    public float HorizontalSpeed { get; set; }

    float runDistance; // how far he's run, which picks the run frame
    int lastRunFrame;

    /// <summary>A foot comes down in his run (twice a cycle), for his steps' sounds.</summary>
    public event System.Action Stepped;

    public bool IsAttacking => playingFrames != null && Time.time - playingStartTime < playingFrames.Length / playingFramesPerSecond;

    /// <summary>The standing attack went on into its second swing (until the attack is over).</summary>
    public bool IsDoubleSwing => doubleSwing && IsAttacking;

    /// <summary>The second swing (or its wind-up) is playing.</summary>
    public bool InSecondSwing => IsDoubleSwing && PlayingFrame >= secondSwingStart;

    int PlayingFrame => (int)((Time.time - playingStartTime) * playingFramesPerSecond);

    /// <summary>Shows this power's blade (a PlayerPowers.Power as an int), or none (-1). A swing already playing keeps its frames.</summary>
    public void UseSkin(int power)
    {
        plain ??= new Skin { idle = idleFrames, run = runFrames, jump = jumpFrames, attack = attackFrames, runningAttack = runningAttackFrames, jumpingAttack = jumpingAttackFrames };
        Skin skin = power >= 0 && power < bladeSkins.Length ? bladeSkins[power] : plain;
        (idleFrames, runFrames, jumpFrames, attackFrames, runningAttackFrames, jumpingAttackFrames) =
            (skin.idle, skin.run, skin.jump, skin.attack, skin.runningAttack, skin.jumpingAttack);
    }

    public void PlayAttack() => Play(FirstSwingOnly(attackFrames, recoveryStart), attackFramesPerSecond, true);
    public void PlayRunningAttack() => Play(FirstSwingOnly(runningAttackFrames, recoveryStart), runningAttackFramesPerSecond, false);
    public void PlayJumpingAttack() => Play(FirstSwingOnly(jumpingAttackFrames, jumpingAttackRecoveryStart), jumpingAttackFramesPerSecond, false);

    /// <summary>
    /// During the standing attack: goes on into the second swing instead of recovering
    /// (from the wind-up, if the first swing is already over). False if it can't.
    /// </summary>
    public bool PlaySecondSwing()
    {
        if (!IsAttacking || !playingStandingAttack || doubleSwing)
            return false;

        if (PlayingFrame >= secondSwingStart)
            playingStartTime = Time.time - secondSwingStart / playingFramesPerSecond;
        playingFrames = attackFrames;
        doubleSwing = true;
        return true;
    }

    Sprite[] FirstSwingOnly(Sprite[] frames, int recovery) => frames.Take(secondSwingStart).Concat(frames.Skip(recovery)).ToArray();

    void Play(Sprite[] frames, float framesPerSecond, bool standing)
    {
        playingFrames = frames;
        playingFramesPerSecond = framesPerSecond;
        playingStartTime = Time.time;
        playingStandingAttack = standing;
        doubleSwing = false;
    }

    void Update()
    {
        if (IsAttacking)
        {
            spriteRenderer.sprite = playingFrames[Mathf.Min(PlayingFrame, playingFrames.Length - 1)];
        }
        else if (IsAirborne && jumpFrames.Length > 0)
        {
            int frame = VerticalSpeed > jumpTopSpeed ? 0 : VerticalSpeed < -jumpTopSpeed ? jumpFrames.Length - 1 : jumpFrames.Length / 2;
            spriteRenderer.sprite = jumpFrames[frame];
        }
        else if (IsRunning && runFrames.Length > 0)
        {
            runDistance += Mathf.Abs(HorizontalSpeed) * Time.deltaTime;
            int frame = (int)(runDistance / runUnitsPerFrame) % runFrames.Length;
            if (frame != lastRunFrame && (frame == 0 || frame == runFrames.Length / 2))
                Stepped?.Invoke();
            lastRunFrame = frame;
            spriteRenderer.sprite = runFrames[frame];
        }
        else if (idleFrames.Length > 0)
        {
            spriteRenderer.sprite = idleFrames[(int)(Time.time * idleFramesPerSecond) % idleFrames.Length];
        }
    }
}
