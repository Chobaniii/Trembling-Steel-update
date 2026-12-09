using System.Collections;
using UnityEngine;

/// <summary>
/// Ground that gives way: once he stands on it, it shakes for a moment, then drops away
/// (its collider off, its sprite sinking and fading) and comes back a few seconds later.
/// The forest's old stone slabs, the sky's clouds, the lava's crust (Kind, for its sounds).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Crumbler : MonoBehaviour
{
    [SerializeField, Tooltip("Its look, a child so it can shake without moving the collider.")] SpriteRenderer sprite;
    [SerializeField, Tooltip("Seconds it shakes after he lands on it.")] float shakeTime = 0.5f;
    [SerializeField, Tooltip("Seconds it's gone before it comes back.")] float goneTime = 3f;
    [SerializeField] Kind kind;

    public enum Kind { Slab, Cloud, Crust }

    Collider2D solid;
    Vector3 home;
    bool crumbling;

    void Awake()
    {
        solid = GetComponent<Collider2D>();
        home = sprite.transform.localPosition;
    }

    void OnCollisionStay2D(Collision2D collision)
    {
        if (!crumbling && collision.collider.CompareTag("Player") && collision.transform.position.y > transform.position.y - 0.05f)
            StartCoroutine(Crumble());
    }

    IEnumerator Crumble()
    {
        crumbling = true;
        if (kind == Kind.Crust)
            Sfx.Play(Sfx.Bank.crustCrack, 0.7f, 0.03f);
        for (float t = 0f; t < shakeTime; t += Time.deltaTime)
        {
            sprite.transform.localPosition = home + (Vector3)(Random.insideUnitCircle * 0.03f);
            yield return null;
        }
        solid.enabled = false;
        Sfx.Play(kind == Kind.Slab ? Sfx.Bank.slabFall : kind == Kind.Cloud ? Sfx.Bank.cloudPuff : Sfx.Bank.crustCollapse, 0.75f);
        for (float t = 0f; t < 0.4f; t += Time.deltaTime)
        {
            sprite.transform.localPosition = home + Vector3.down * (t * 2f);
            sprite.color = new Color(1f, 1f, 1f, 1f - t / 0.4f);
            yield return null;
        }
        sprite.enabled = false;
        yield return new WaitForSeconds(goneTime);

        sprite.transform.localPosition = home;
        sprite.color = Color.white;
        sprite.enabled = true;
        solid.enabled = true;
        crumbling = false;
    }
}
