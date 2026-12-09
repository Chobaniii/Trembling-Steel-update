using UnityEngine;

/// <summary>
/// Sends him up: the forest's mushroom he bounces off as he runs over it (squashing), or
/// the sky's updraft that carries him up while he's in it, to the top of its trigger. Or,
/// with a Throw Velocity, the sky's gust that throws him across as he steps in. Needs a
/// trigger collider.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Launcher : MonoBehaviour
{
    [SerializeField, Tooltip("His upward speed in it, in units per second.")] float speed = 22f;
    [SerializeField, Tooltip("Squashed by a bounce (the mushroom's cap). None for an updraft.")] Transform squash;
    [SerializeField, Tooltip("A gust: the course it throws him on as he steps in (see PlayerController.Throw). Zero for the others.")] Vector2 throwVelocity;

    float nextWind;

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.TryGetComponent(out PlayerController player))
            return;
        if (throwVelocity != Vector2.zero)
        {
            player.Throw(throwVelocity);
            Sfx.Play(Sfx.Bank.gustLaunch, 0.85f, 0.05f);
            Sfx.Play(Sfx.Bank.gustBurst, 0.6f, 0.05f);
        }
        else if (squash == null && Time.time >= nextWind) // into an updraft
        {
            Sfx.Play(Sfx.Bank.windLaunch, 0.8f, 0.03f);
            Sfx.Play(Sfx.Bank.updraft, 0.6f, 0.03f);
            nextWind = Time.time + 0.5f;
        }
    }

    void OnTriggerStay2D(Collider2D other)
    {
        if (throwVelocity == Vector2.zero && other.TryGetComponent(out PlayerController player) && player.Launch(speed) && squash != null)
        {
            squash.localScale = new Vector3(1.2f, 0.65f, 1f);
            Sfx.Play(Sfx.Bank.bounce, 0.85f, 0.06f);
        }
    }

    void Update()
    {
        if (squash != null)
            squash.localScale = Vector3.MoveTowards(squash.localScale, Vector3.one, 3f * Time.deltaTime);
    }
}
