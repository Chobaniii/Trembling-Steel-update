using UnityEngine;

/// <summary>
/// A short-lived sprite from one of his powers (a flame, an ice crystal, a bolt, a boulder):
/// it plays its frames, grows in, moves and falls, fades out at the end, then removes itself.
/// </summary>
public class PowerFx : MonoBehaviour
{
    Sprite[] frames;
    float framesPerSecond, life, age, scale, gravity;
    Vector2 velocity;
    Color color;
    SpriteRenderer spriteRenderer;

    public static PowerFx Spawn(Sprite[] frames, Vector2 position, float scale, float life,
                                Vector2 velocity = default, float gravity = 0f, Color? color = null, float framesPerSecond = 12f)
    {
        var fx = new GameObject("PowerFx").AddComponent<PowerFx>();
        fx.transform.position = position;
        fx.spriteRenderer = fx.gameObject.AddComponent<SpriteRenderer>();
        fx.spriteRenderer.sortingOrder = 15; // in front of him and the enemies, behind the ground's grass
        fx.frames = frames;
        fx.scale = scale;
        fx.life = life;
        fx.velocity = velocity;
        fx.gravity = gravity;
        fx.color = color ?? Color.white;
        fx.framesPerSecond = framesPerSecond;
        fx.Update();
        return fx;
    }

    void Update()
    {
        age += Time.deltaTime;
        if (age >= life)
        {
            Destroy(gameObject);
            return;
        }
        spriteRenderer.sprite = frames[(int)(age * framesPerSecond) % frames.Length];
        velocity.y -= gravity * Time.deltaTime;
        transform.position += (Vector3)(velocity * Time.deltaTime);
        float size = scale * Mathf.Min(1f, 0.3f + age / 0.1f);
        transform.localScale = new Vector3(size, size, 1f);
        spriteRenderer.color = new Color(color.r, color.g, color.b, color.a * Mathf.Clamp01((life - age) / 0.25f));
    }
}
