using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The powers he takes from the bosses: beating a territory's boss unlocks its blade (fire
/// from the lava's, ice from the ice's, storm from the sky's, stone from the stronghold's).
/// Blade (F) draws or puts away the selected power, Switch Power (Tab) picks another one he
/// has. While a blade is out its meter drains every second, and using it costs meter:
/// swings, E, R, holding Attack (J), and the ultimate (Q, which then waits 30 seconds).
/// Each power has a full meter (100) every level; once it's spent, that power is gone until
/// the next level.
///
///   Fire:  swings do 1.5 and set enemies burning. E: a pillar of fire rises under the
///          nearest enemy (or 4 units ahead). Hold J: fire all round him, 4 damage, burning.
///          Q: everything on screen catches fire, 10 damage, burning.
///   Ice:   swings freeze for 2 seconds. E: a shard of ice that freezes for 5. R: five
///          icicles rise one after another, from where he stands onward. Q: a blizzard
///          freezes everything on screen for 10 seconds (bosses 3).
///   Storm: while it's out he runs and jumps 1.25x. E: a zap that paralyzes for 1 second.
///          R: lifts the nearest enemy into the air for 3. Q: everything on screen is thrown
///          up, zapped and dropped, paralyzed for 5 (bosses aren't lifted, and only 2).
///   Stone: while it's out a shield halves the damage he takes. E: a boulder thrown at the
///          nearest enemy, 2 damage and stunned for 3. Hold J: he can't be knocked back, takes
///          a quarter of the damage and his sword does double. Q: a meteor on everything on
///          screen, 20 damage (bosses 5).
/// </summary>
public class PlayerPowers : MonoBehaviour
{
    public enum Power { Fire, Ice, Storm, Stone }

    // What each power costs from its meter, in Power order: each second its blade is out,
    // each swing, E, R and the hold on J (-1: it has none). The ultimate is always 50.
    static readonly float[] DrainPerSecond = { 1f, 1f, 1f, 2f };
    static readonly float[] SwingCost = { 4f, 4f, 0f, 0f };
    static readonly float[] ECost = { 6f, 6f, 6f, 6f };
    static readonly float[] RCost = { -1f, 6f, 8f, -1f };
    static readonly float[] HoldCost = { 6f, -1f, -1f, 8f };
    const float FullMeter = 100f, UltimateCost = 50f, UltimateCooldown = 30f, HoldTime = 0.4f;
    public static readonly string[] Names = { "FIRE BLADE", "ICE BLADE", "STORM BLADE", "STONE BLADE" };

    static readonly Color FrozenTint = new Color(0.6f, 0.82f, 1f), ParalyzedTint = new Color(1f, 0.95f, 0.45f), StunnedTint = new Color(0.62f, 0.6f, 0.58f);

    [SerializeField, Tooltip("The boss scene whose clearing unlocks each power, in Power order.")]
    string[] unlockedBy = { "LavaBoss", "IceBoss", "AirBoss", "ForestBoss" };

    [Header("Input")]
    [SerializeField] InputActionReference bladeAction;
    [SerializeField] InputActionReference switchAction;
    [SerializeField] InputActionReference abilityAction;
    [SerializeField] InputActionReference ability2Action;
    [SerializeField] InputActionReference ultimateAction;
    [SerializeField] InputActionReference attackAction;

    [Header("Looks")]
    [SerializeField] Sprite[] flames;
    [SerializeField] Sprite[] iceShards;
    [SerializeField] Sprite[] bolts;
    [SerializeField] Sprite boulder;
    [SerializeField] Sprite shield;
    [SerializeField, Tooltip("Covers the screen for the ultimates' flash.")] Image screenTint;
    [SerializeField, Tooltip("Each power's sword (Power order), dropping into his hand as its blade is drawn.")] Sprite[] swords;
    [SerializeField, Tooltip("Each power's bit (Power order: a flame, a snowflake, a gust, a rock), thrown off his swings with its blade out.")] Sprite[] powerBits;

    [SerializeField] PlayerController player;
    [SerializeField] SpriteRenderer body;

    readonly bool[] unlocked = new bool[4];
    readonly float[] meter = { FullMeter, FullMeter, FullMeter, FullMeter };
    readonly float[] ultimateReadyAt = new float[4];
    readonly bool[] drawn = new bool[4]; // once a power's blade is out it stays out until its meter is spent
    float attackHeldSince = -1f, nextSparkle;
    bool holdUsed;
    GameObject shieldBubble;
    PlayerAnimation look;
    int shownSkin = -1; // the blade his frames show (see PlayerAnimation.UseSkin)
    const int GoldenSkin = 4; // after the four powers' skins

    public bool HasAny => unlocked.Any(has => has);
    public bool Golden { get; private set; } // the golden blade (see GameProgress.GoldenBlade): no meter used, ultimates back in 3 seconds
    public Power Active { get; private set; }
    public bool BladeOut => drawn[(int)Active] && Meter > 0f;
    public bool StoneStance { get; private set; } // holding J with the stone blade out
    public float Meter => meter[(int)Active];
    public float UltimateWait => Mathf.Max(0f, ultimateReadyAt[(int)Active] - Time.time);

    // What his other parts ask: how hard his sword hits, how fast he runs and how high he
    // jumps, how much of a hit he takes, and whether it knocks him back.
    public float SwordDamage => !BladeOut ? 1f : (Active == Power.Fire ? 1.5f : 1f) * (StoneStance ? 2f : 1f);
    public float SpeedMultiplier => BladeOut && Active == Power.Storm ? 1.25f : 1f;
    public float JumpMultiplier => SpeedMultiplier;
    public float DamageTaken => StoneStance ? 0.25f : BladeOut && Active == Power.Stone ? 0.5f : 1f;
    public bool NoKnockback => StoneStance;

    float Facing => body.flipX ? -1f : 1f; // the art faces right
    Vector2 Feet => transform.position;
    Vector2 Hand => Feet + new Vector2(Facing * 0.3f, 0.4f);

    void Awake()
    {
        for (int i = 0; i < unlocked.Length; i++)
            unlocked[i] = GameProgress.IsCleared(unlockedBy[i]);
        Active = (Power)Mathf.Max(0, System.Array.IndexOf(unlocked, true));
        Golden = GameProgress.GoldenBlade;
        look = GetComponent<PlayerAnimation>();

        // The stone blade's shield: a ring around him, the same size whatever his scale.
        shieldBubble = new GameObject("Shield");
        shieldBubble.transform.SetParent(transform, false);
        float scale = transform.lossyScale.x;
        shieldBubble.transform.localPosition = new Vector3(0f, 0.42f / scale, 0f);
        shieldBubble.transform.localScale = Vector3.one * (1.15f / shield.bounds.size.x / scale);
        var ring = shieldBubble.AddComponent<SpriteRenderer>();
        ring.sprite = shield;
        ring.sortingOrder = 11;
        shieldBubble.SetActive(false);
    }

    void OnEnable()
    {
        foreach (InputActionReference action in new[] { bladeAction, switchAction, abilityAction, ability2Action, ultimateAction })
            action.action.Enable();
    }

    void Update()
    {
        if (!HasAny || !player.InputEnabled)
        {
            StoneStance = false;
            return;
        }

        if (switchAction.action.WasPressedThisFrame() && unlocked.Count(has => has) > 1)
            Sfx.Play(Sfx.Bank.switchBlade, 0.8f, 0.03f);
        if (switchAction.action.WasPressedThisFrame())
            Switch();
        if (bladeAction.action.WasPressedThisFrame())
        {
            if (!drawn[(int)Active] && Meter > 0f)
                Sfx.Play(Sfx.Bank.draw, 0.8f, 0.02f);
            if (!drawn[(int)Active] && Meter > 0f && Golden) // the golden blade stays: just the power's bits burst off it
                StartCoroutine(Bits(0f));
            else if (!drawn[(int)Active] && Meter > 0f) // the power's sword appears over his head and drops into his hand
                PowerFx.Spawn(new[] { swords[(int)Active] }, Feet + Vector2.up * 1.3f, 1f, 0.6f, new Vector2(Facing * 0.5f, -1.6f));
            drawn[(int)Active] = true;
        }

        int power = (int)Active;
        if (BladeOut)
        {
            Spend(DrainPerSecond[power] * Time.deltaTime);
            if (abilityAction.action.WasPressedThisFrame() && Afford(ECost[power]))
                Ability();
            if (ability2Action.action.WasPressedThisFrame() && RCost[power] >= 0f && Afford(RCost[power]))
                Ability2();
            if (ultimateAction.action.WasPressedThisFrame() && UltimateWait <= 0f && Afford(UltimateCost))
            {
                ultimateReadyAt[power] = Time.time + (Golden ? 3f : UltimateCooldown);
                Sfx.Play(Sfx.Bank.heavyDouble, 0.95f, 0.025f);
                Ultimate();
            }
            UpdateHold(power);
            Sparkle();
        }
        else
        {
            StoneStance = false;
        }
        shieldBubble.SetActive(BladeOut && Active == Power.Stone);
    }

    /// <summary>The golden blade, from now on (he rises with it in the Reckoning): every meter full and never used up.</summary>
    public void BecomeGolden()
    {
        Golden = true;
        GameProgress.GoldenBlade = true;
        for (int i = 0; i < meter.Length; i++)
            meter[i] = FullMeter;
    }

    // His frames follow the blade that's out, whatever changed it (drawn, switched, spent).
    // Once he has the golden blade it's the only one he shows.
    void LateUpdate()
    {
        int skin = Golden ? GoldenSkin : BladeOut ? (int)Active : -1;
        if (skin != shownSkin && look != null)
        {
            look.UseSkin(skin);
            shownSkin = skin;
        }
    }

    // Next power he has; its blade is out if it was drawn before (only the selected one drains).
    void Switch()
    {
        for (int step = 1; step <= unlocked.Length; step++)
        {
            int next = ((int)Active + step) % unlocked.Length;
            if (!unlocked[next])
                continue;
            Active = (Power)next;
            return;
        }
    }

    // Pays the cost if there's enough meter left.
    bool Afford(float cost)
    {
        if (Meter < cost)
        {
            EmptySound();
            return false;
        }
        Spend(cost);
        return true;
    }

    // Takes from the meter; once it's empty, the power is gone until the next level.
    void Spend(float amount)
    {
        if (Golden)
            return;
        bool had = Meter > 0f;
        meter[(int)Active] = Mathf.Max(0f, Meter - amount);
        if (Meter <= 0f)
            StoneStance = false;
        if (had && Meter <= 0f)
            EmptySound();
    }

    // Its meter's run out, or he tried a power it hasn't enough left for (not more than once a second).
    float nextEmptySound;
    void EmptySound()
    {
        if (Time.time < nextEmptySound)
            return;
        nextEmptySound = Time.time + 1f;
        Sfx.Play(Sfx.Bank.powerEmpty, 0.7f, 0.03f);
    }

    // Holding J: the fire's ring of flame once per hold, the stone's stance for as long as it's held.
    void UpdateHold(int power)
    {
        if (!attackAction.action.IsPressed())
        {
            attackHeldSince = -1f;
            holdUsed = false;
            StoneStance = false;
            return;
        }
        if (attackHeldSince < 0f)
            attackHeldSince = Time.time;
        if (holdUsed || Time.time - attackHeldSince < HoldTime || HoldCost[power] < 0f)
            return;

        holdUsed = true;
        if (!Afford(HoldCost[power]))
            return;
        if (Active == Power.Fire)
            FlameRing();
        else
            StoneStance = BladeOut;
    }

    /// <summary>A swing started (PlayerController): it costs meter with the fire or ice blade out.</summary>
    public void OnSwing()
    {
        if (!BladeOut)
            return;
        Spend(Mathf.Min(SwingCost[(int)Active], Meter));
        StartCoroutine(Bits(0.12f)); // as the blade comes through
    }

    // The power's bits thrown off in front of him: flames rising, snowflakes drifting down,
    // gusts blowing ahead, rocks flung up and falling.
    IEnumerator Bits(float delay)
    {
        yield return new WaitForSeconds(delay);
        Sprite[] bit = { powerBits[(int)Active] };
        for (int i = 0; i < 5; i++)
        {
            Vector2 at = Feet + new Vector2(Facing * Random.Range(0.35f, 1.1f), Random.Range(0.15f, 0.95f));
            float size = Random.Range(0.8f, 1.2f);
            PowerFx fx = Active switch
            {
                Power.Fire => PowerFx.Spawn(bit, at, size, 0.5f, new Vector2(Facing * 0.3f, 1.4f)),
                Power.Ice => PowerFx.Spawn(bit, at, size, 0.7f, new Vector2(Facing * 0.5f, -0.5f)),
                Power.Storm => PowerFx.Spawn(bit, at, size * 0.8f, 0.45f, new Vector2(Facing * 3f, 0f)),
                _ => PowerFx.Spawn(bit, at, size, 0.7f, new Vector2(Facing * Random.Range(0.8f, 2f), Random.Range(1f, 2.5f)), 9f),
            };
            fx.GetComponent<SpriteRenderer>().flipX = Facing < 0f; // the gust blows the way he swings
        }
    }

    /// <summary>His sword hit an enemy: the fire sets it burning, the ice freezes it.</summary>
    public void OnSwordHit(Enemy enemy)
    {
        if (!BladeOut)
            return;
        if (Active == Power.Fire)
        {
            enemy.Burn();
            Burst(flames, enemy);
        }
        else if (Active == Power.Ice)
        {
            enemy.Stop(2f, FrozenTint);
            Burst(new[] { powerBits[(int)Power.Ice] }, enemy); // snowflakes, as off its swings
        }
    }

    // ---------------------------------------------------------------- abilities

    void Ability()
    {
        switch (Active)
        {
            case Power.Fire:
                Enemy target = Nearest(4f);
                StartCoroutine(FirePillar(new Vector2(target != null ? target.transform.position.x : Feet.x + Facing * 4f, Feet.y)));
                break;
            case Power.Ice:
                StartCoroutine(IceShot());
                break;
            case Power.Storm:
                Enemy zapped = Nearest(6f);
                if (zapped != null)
                {
                    Zap(zapped);
                    zapped.Stop(1f, ParalyzedTint);
                }
                break;
            case Power.Stone:
                StartCoroutine(ThrowBoulder(Nearest(8f)));
                break;
        }
    }

    void Ability2()
    {
        if (Active == Power.Ice)
        {
            StartCoroutine(Icicles());
        }
        else if (Active == Power.Storm)
        {
            Enemy lifted = Nearest(6f);
            if (lifted != null)
            {
                Zap(lifted);
                lifted.Lift(1.2f, 3f);
            }
        }
    }

    void Ultimate()
    {
        Enemy[] seen = OnScreen();
        Camera view = Camera.main;
        float halfWidth = view.orthographicSize * view.aspect;
        switch (Active)
        {
            case Power.Fire: // everything he can see catches fire
                Flash(new Color(1f, 0.45f, 0.1f, 0.45f));
                for (float x = -halfWidth - 1f; x <= halfWidth + 1f; x += 0.3f) // a little past the edges, in case the camera is still catching up
                    PowerFx.Spawn(flames, new Vector2(view.transform.position.x + x, Feet.y - 0.05f), Random.Range(2f, 3.2f), Random.Range(1.2f, 1.8f), framesPerSecond: Random.Range(9f, 14f));
                foreach (Enemy enemy in seen)
                {
                    enemy.TakeHit(10f);
                    enemy.Burn();
                }
                break;
            case Power.Ice: // a blizzard
                Flash(new Color(0.85f, 0.93f, 1f, 0.6f));
                for (int i = 0; i < 40; i++)
                {
                    var top = new Vector2(view.transform.position.x + Random.Range(-halfWidth, halfWidth + 2f), view.transform.position.y + view.orthographicSize);
                    PowerFx.Spawn(iceShards, top, 1f, 1.6f, new Vector2(-1.8f, -4.5f) * Random.Range(0.7f, 1.2f));
                }
                foreach (Enemy enemy in seen)
                    enemy.Stop(enemy.IsBoss ? 3f : 10f, FrozenTint);
                break;
            case Power.Storm:
                StartCoroutine(Thunderstorm(seen));
                break;
            case Power.Stone:
                foreach (Enemy enemy in seen)
                    StartCoroutine(Meteor(enemy));
                break;
        }
    }

    IEnumerator FirePillar(Vector2 at)
    {
        for (int i = 0; i < 4; i++)
            PowerFx.Spawn(flames, at + new Vector2(Random.Range(-0.12f, 0.12f), i * 0.32f - 0.1f), 2.4f - i * 0.3f, 0.9f, new Vector2(0f, 0.5f), framesPerSecond: 12f + i);
        yield return new WaitForSeconds(0.1f);
        foreach (Enemy enemy in Near(at, 0.6f, 1.6f))
        {
            enemy.TakeHit(2f);
            enemy.Burn();
        }
    }

    void FlameRing()
    {
        Vector2 middle = Feet + new Vector2(0f, 0.3f);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * Mathf.PI * 2f / 12f;
            PowerFx.Spawn(flames, middle + new Vector2(Mathf.Cos(angle) * 0.65f, Mathf.Sin(angle) * 0.45f - 0.15f), 1.8f, 0.7f, framesPerSecond: 12f + i % 3);
        }
        foreach (Enemy enemy in Alive().Where(enemy => DistanceTo(enemy, middle) < 1.2f))
        {
            enemy.TakeHit(4f);
            enemy.Burn();
        }
    }

    IEnumerator IceShot()
    {
        float direction = Facing;
        PowerFx shard = PowerFx.Spawn(new[] { iceShards[0] }, Hand, 1.6f, 1f, new Vector2(direction * 9f, 0f));
        shard.transform.rotation = Quaternion.Euler(0f, 0f, direction > 0f ? -90f : 90f); // point first
        for (float t = 0f; t < 0.9f && shard != null; t += Time.deltaTime)
        {
            Enemy hit = Alive().FirstOrDefault(enemy => DistanceTo(enemy, shard.transform.position) < 0.3f);
            if (hit != null)
            {
                hit.TakeHit(1f);
                hit.Stop(5f, FrozenTint);
                Burst(iceShards, hit);
                Destroy(shard.gameObject);
                yield break;
            }
            yield return null;
        }
    }

    // One after another, from where he stands onward; each enemy is caught once.
    IEnumerator Icicles()
    {
        float direction = Facing;
        Vector2 from = Feet;
        var caught = new HashSet<Enemy>();
        for (int i = 0; i < 5; i++)
        {
            Vector2 at = from + new Vector2(direction * 0.55f * i, -0.05f);
            PowerFx.Spawn(new[] { iceShards[i % iceShards.Length] }, at, 3f, 0.8f);
            foreach (Enemy enemy in Near(at, 0.45f, 1.6f).Where(caught.Add))
            {
                enemy.TakeHit(1f);
                enemy.Stop(3f, FrozenTint);
            }
            yield return new WaitForSeconds(0.1f);
        }
    }

    IEnumerator ThrowBoulder(Enemy target)
    {
        Vector2 from = Hand + Vector2.up * 0.2f;
        Vector2 miss = from + new Vector2(Facing * 4f, -0.6f);
        PowerFx rock = PowerFx.Spawn(new[] { boulder }, from, 1.6f, 0.6f);
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            if (rock == null)
                yield break;
            Vector2 to = target != null && target.enabled ? Center(target) : miss; // it homes in
            rock.transform.position = Vector2.Lerp(from, to, t / 0.5f) + Vector2.up * Mathf.Sin(Mathf.PI * t / 0.5f) * 0.9f;
            yield return null;
        }
        if (target != null && target.enabled)
        {
            target.TakeHit(2f);
            target.Stop(3f, StunnedTint);
        }
    }

    IEnumerator Thunderstorm(Enemy[] seen)
    {
        Flash(new Color(1f, 0.95f, 0.5f, 0.45f));
        foreach (Enemy enemy in seen.Where(enemy => !enemy.IsBoss))
        {
            enemy.Lift(1.6f, 1.2f);
            enemy.Stop(1.2f + 5f, ParalyzedTint); // helpless up there, then paralyzed once dropped
        }
        yield return new WaitForSeconds(0.8f); // at the top
        foreach (Enemy enemy in seen.Where(enemy => enemy != null && enemy.enabled))
        {
            Zap(enemy);
            if (enemy.IsBoss)
                enemy.Stop(2f, ParalyzedTint);
        }
    }

    IEnumerator Meteor(Enemy target)
    {
        Camera view = Camera.main;
        var from = new Vector2(target.transform.position.x - 2.5f, view.transform.position.y + view.orthographicSize + 1f);
        PowerFx rock = PowerFx.Spawn(new[] { boulder }, from, 3.5f, 1f);
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            if (rock == null || target == null)
                yield break;
            rock.transform.position = Vector2.Lerp(from, Center(target), t / 0.7f);
            PowerFx.Spawn(flames, rock.transform.position, 1.6f, 0.3f); // its fiery trail
            yield return null;
        }
        if (target != null && target.enabled)
            target.TakeHit(target.IsBoss ? 5f : 20f);
        if (rock != null)
            Destroy(rock.gameObject);
    }

    // A few bolts along the line from his hand to the enemy.
    void Zap(Enemy enemy)
    {
        Vector2 to = Center(enemy);
        for (int i = 1; i <= 4; i++)
            PowerFx.Spawn(bolts, Vector2.Lerp(Hand, to, i / 4f) + Random.insideUnitCircle * 0.1f, 2f, 0.3f, framesPerSecond: 20f);
    }

    // A handful of bits flying off an enemy.
    void Burst(Sprite[] sprites, Enemy enemy)
    {
        for (int i = 0; i < 5; i++)
            PowerFx.Spawn(sprites, Center(enemy), 1.2f, 0.4f, Random.insideUnitCircle * 2f + Vector2.up, 4f);
    }

    // Bits of the blade's element coming off his sword while it's out.
    void Sparkle()
    {
        if (Time.time < nextSparkle || Active == Power.Stone)
            return;
        nextSparkle = Time.time + 0.12f;
        Sprite[] sprites = Active == Power.Fire ? flames : Active == Power.Ice ? new[] { powerBits[(int)Power.Ice] } : bolts; // the ice's snowflakes, as off its swings
        Vector2 velocity = Active == Power.Fire ? new Vector2(0f, 0.8f) : Active == Power.Ice ? new Vector2(0f, -0.4f) : Vector2.zero;
        PowerFx.Spawn(sprites, Hand + Random.insideUnitCircle * 0.12f, 0.8f, 0.35f, velocity);
    }

    void Flash(Color color)
    {
        if (screenTint != null)
            StartCoroutine(FlashScreen(color));
    }

    IEnumerator FlashScreen(Color color)
    {
        screenTint.gameObject.SetActive(true);
        for (float t = 0f; t < 0.9f; t += Time.deltaTime)
        {
            screenTint.color = new Color(color.r, color.g, color.b, color.a * (1f - t / 0.9f));
            yield return null;
        }
        screenTint.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- finding enemies

    static Enemy[] Alive() => FindObjectsByType<Enemy>(FindObjectsSortMode.None).Where(enemy => enemy.enabled).ToArray();

    static Vector2 Center(Enemy enemy) => enemy.GetComponent<Collider2D>().bounds.center;

    static float DistanceTo(Enemy enemy, Vector2 point) => Mathf.Sqrt(enemy.GetComponent<Collider2D>().bounds.SqrDistance(point));

    Enemy Nearest(float range) => Alive().Where(enemy => DistanceTo(enemy, Feet + Vector2.up * 0.4f) <= range)
        .OrderBy(enemy => DistanceTo(enemy, Feet + Vector2.up * 0.4f)).FirstOrDefault();

    // Enemies whose body is within halfWidth of x, from just under `at` to `height` above it.
    static IEnumerable<Enemy> Near(Vector2 at, float halfWidth, float height) =>
        Alive().Where(enemy =>
        {
            Bounds bounds = enemy.GetComponent<Collider2D>().bounds;
            return bounds.max.x > at.x - halfWidth && bounds.min.x < at.x + halfWidth && bounds.max.y > at.y - 0.2f && bounds.min.y < at.y + height;
        });

    static Enemy[] OnScreen()
    {
        Camera view = Camera.main;
        float halfHeight = view.orthographicSize, halfWidth = halfHeight * view.aspect;
        Vector2 middle = view.transform.position;
        return Alive().Where(enemy =>
        {
            Vector2 at = Center(enemy);
            return Mathf.Abs(at.x - middle.x) < halfWidth && Mathf.Abs(at.y - middle.y) < halfHeight + 0.5f;
        }).ToArray();
    }
}
