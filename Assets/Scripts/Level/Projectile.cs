using UnityEngine;

/// <summary>
/// Something an enemy throws or shoots at him (see Enemy's Projectile). A Stone Hurler's
/// boulder is lobbed up and over (clearing the ledge it's thrown from) to where he was,
/// spinning; a skeleton's arrow flies straight at him, pointing the way it flies; a wraith
/// hurls itself at him, upright. Each breaks on the ground or on him (hurting him); his
/// sword smashes it in the air.
/// </summary>
public class Projectile : MonoBehaviour
{
    const float Gravity = 14f;

    Vector2 velocity;
    float damage, age, gravity;
    int impact;
    bool spins;
    Sprite[] frames; // played through (a fireball's flames), or just the one
    SpriteRenderer sprite;

    /// <summary>Lobs a boulder from `from` to land on `at`, its arc topping out a unit above the higher of the two.</summary>
    public static void Throw(Sprite[] look, float scale, Vector2 from, Vector2 at, float damage, int impact)
    {
        float apex = Mathf.Max(from.y, at.y) + 1f, up = Mathf.Sqrt(2f * Gravity * (apex - from.y));
        float time = (up + Mathf.Sqrt(2f * Gravity * (apex - at.y))) / Gravity;
        Projectile boulder = Make(look, scale, from, damage, impact);
        (boulder.velocity, boulder.gravity, boulder.spins) = (new Vector2((at.x - from.x) / time, up), Gravity, true);
    }

    /// <summary>Shoots one (an arrow, a fireball) from `from` straight at `at`, `speed` units a second, turned to point the way it flies (its art points `artAngle` degrees from right), or, Upright, just facing that way (a wraith).</summary>
    public static Projectile Shoot(Sprite[] look, float scale, Vector2 from, Vector2 at, float damage, int impact, float speed, float artAngle = 0f, bool upright = false)
    {
        Projectile shot = Make(look, scale, from, damage, impact);
        shot.velocity = (at - from).normalized * speed;
        if (upright)
            shot.sprite.flipX = shot.velocity.x < 0f;
        else
            shot.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(shot.velocity.y, shot.velocity.x) * Mathf.Rad2Deg - artAngle);
        return shot;
    }

    static Projectile Make(Sprite[] look, float scale, Vector2 from, float damage, int impact)
    {
        var made = new GameObject(look[0].name, typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D)).AddComponent<Projectile>();
        made.transform.position = from;
        made.transform.localScale = Vector3.one * scale;
        made.sprite = made.GetComponent<SpriteRenderer>();
        made.frames = look;
        made.sprite.sprite = look[0];
        made.sprite.sortingOrder = 12; // in front of him and the enemies
        made.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var hitBox = made.GetComponent<CircleCollider2D>();
        hitBox.isTrigger = true;
        hitBox.radius = Mathf.Min(look[0].bounds.extents.x, look[0].bounds.extents.y + 0.05f) * 0.8f;
        (made.damage, made.impact) = (damage, impact);
        return made;
    }

    void Update()
    {
        age += Time.deltaTime;
        sprite.sprite = frames[(int)(age * 12f) % frames.Length];
        velocity.y -= gravity * Time.deltaTime;
        transform.position += (Vector3)(velocity * Time.deltaTime);
        if (spins)
            transform.Rotate(0f, 0f, -velocity.x * 120f * Time.deltaTime);
        if (age > 0.2f && Physics2D.OverlapCircle(transform.position, 0.05f, LayerMask.GetMask("Ground")) || age > 5f)
            Smash();
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.TryGetComponent(out PlayerHealth health))
        {
            health.TakeDamage(damage, transform.position, impact);
            Smash();
        }
    }

    /// <summary>Breaks it into bits (it hit something, or his sword hit it).</summary>
    public void Smash()
    {
        for (int i = 0; i < 5; i++)
            PowerFx.Spawn(new[] { sprite.sprite }, transform.position, transform.localScale.x * 0.3f, 0.5f,
                new Vector2(Random.Range(-2f, 2f), Random.Range(1f, 3f)), 12f);
        Destroy(gameObject);
    }
}
