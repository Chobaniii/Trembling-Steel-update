using System.Collections;
using UnityEngine;

/// <summary>
/// An icicle hanging over his path. When he comes near it shakes, then falls and shatters
/// on the ground, hurting him if it hits him on the way down. It grows back a few seconds
/// later. Needs a trigger collider and a kinematic Rigidbody2D.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Dropper : MonoBehaviour
{
    [SerializeField, Tooltip("How near he comes, sideways, before it falls.")] float triggerDistance = 1.8f;
    [SerializeField, Tooltip("The ground's height below it, where it shatters.")] float groundY;
    [SerializeField] float shakeTime = 0.35f;
    [SerializeField, Tooltip("Units/s² it falls at.")] float gravity = 30f;
    [SerializeField, Tooltip("Seconds before it grows back.")] float regrowTime = 4f;
    [SerializeField, Tooltip("Bits it shatters into.")] Sprite[] shards;

    Transform player;
    Vector3 home;
    bool falling;
    SpriteRenderer sprite;
    Collider2D hurtBox;

    void Start()
    {
        player = GameObject.FindWithTag("Player").transform;
        home = transform.position;
        sprite = GetComponent<SpriteRenderer>();
        hurtBox = GetComponent<Collider2D>();
    }

    void Update()
    {
        if (!falling && Mathf.Abs(player.position.x - home.x) < triggerDistance && player.position.y < home.y)
            StartCoroutine(Fall());
    }

    IEnumerator Fall()
    {
        falling = true;
        Sfx.Play(Sfx.Bank.icicleTremble, 0.7f, 0.03f);
        for (float t = 0f; t < shakeTime; t += Time.deltaTime)
        {
            transform.position = home + Vector3.right * (Mathf.Sin(t * 90f) * 0.02f);
            yield return null;
        }
        transform.position = home;
        Sfx.Play(Sfx.Bank.icicleFall, 0.7f, 0.03f);
        float speed = 0f;
        while (transform.position.y > groundY)
        {
            speed += gravity * Time.deltaTime;
            transform.position += Vector3.down * (speed * Time.deltaTime);
            yield return null;
        }

        sprite.enabled = false;
        hurtBox.enabled = false;
        Sfx.Play(Sfx.Bank.iceShatter, 0.8f);
        for (int i = 0; i < 5; i++)
            PowerFx.Spawn(shards, new Vector2(home.x, groundY + 0.1f), 0.6f, 0.5f, new Vector2(Random.Range(-1.5f, 1.5f), Random.Range(1.5f, 3f)), 12f);
        yield return new WaitForSeconds(regrowTime);

        transform.position = home;
        sprite.enabled = true;
        hurtBox.enabled = true;
        for (float t = 0f; t < 0.3f; t += Time.deltaTime) // grows back down from the ledge
        {
            transform.localScale = new Vector3(1f, t / 0.3f, 1f);
            yield return null;
        }
        transform.localScale = Vector3.one;
        falling = false;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (falling && other.TryGetComponent(out PlayerHealth health))
            health.TakeDamage(1f, transform.position);
    }
}
