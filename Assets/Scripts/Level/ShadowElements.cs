using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The Shadow Man's element powers, one at random each time he casts (Enemy's Element move),
/// the element's bits bursting from his hand: Fire calls a giant fireball down on the knight from
/// the sky; Ice turns the floor to ice, slippery, for a while; Stone hardens him, taking half
/// damage for a while, grey; Wind blasts the knight away from him. Not the ice or the stone
/// again while it's still on.
/// </summary>
public class ShadowElements : MonoBehaviour
{
    public enum Element { Fire, Ice, Stone, Wind }

    [SerializeField, Tooltip("The giant fireball's frames.")] Sprite[] fireball;
    [SerializeField, Tooltip("Each element's bit, in Element order, burst from his hand as he casts it.")] Sprite[] bits;
    [SerializeField, Tooltip("Seconds the ice and the stone last.")] float lasts = 6f;
    [SerializeField, Tooltip("How far each way from the knight the floor freezes.")] float iceReach = 8f;
    [SerializeField, Tooltip("The floor while it's ice.")] Color iceColor = new Color(0.65f, 0.85f, 1f);
    [SerializeField, Tooltip("His color while he's stone.")] Color stoneColor = new Color(0.62f, 0.56f, 0.5f);
    [SerializeField, Tooltip("How fast the wind throws the knight away (x) and up (y).")] Vector2 blast = new Vector2(10f, 5f);

    /// <summary>The element cast last (for its sound and look in tests).</summary>
    public Element Last { get; private set; }

    bool icy;

    public void Cast(Enemy self, PlayerHealth target, float direction, Vector2 hand, int damage, int sound)
    {
        var ready = new List<Element> { Element.Fire, Element.Wind };
        if (!icy)
            ready.Add(Element.Ice);
        if (self.DamageTaken >= 1f)
            ready.Add(Element.Stone);
        Last = ready[Random.Range(0, ready.Count)];
        for (int i = 0; i < 6; i++)
            PowerFx.Spawn(new[] { bits[(int)Last] }, hand, 1.2f, 0.6f, Random.insideUnitCircle * 2f + Vector2.up);

        Vector2 him = target.transform.position;
        switch (Last)
        {
            case Element.Fire:
                Projectile.Shoot(fireball, 1f, him + new Vector2(-direction * 2.5f, 7f), him + Vector2.up * 0.4f, damage, sound, 7f, -32f);
                break;
            case Element.Ice:
                StartCoroutine(Ice(him));
                break;
            case Element.Stone:
                StartCoroutine(Stone(self));
                break;
            case Element.Wind:
                for (int i = 0; i < 8; i++)
                    PowerFx.Spawn(new[] { bits[(int)Element.Wind] }, hand, 1f, 0.5f, new Vector2(direction * Random.Range(6f, 10f), Random.Range(-1f, 2f)));
                if (target.TryGetComponent(out PlayerController player) && player.InputEnabled)
                    player.Throw(new Vector2(direction * blast.x, blast.y));
                break;
        }
    }

    // The floor around him turns to ice (the ground's own art tinted), then thaws.
    IEnumerator Ice(Vector2 him)
    {
        icy = true;
        var floors = new List<Slippery>();
        var art = new HashSet<SpriteRenderer>();
        foreach (Collider2D floor in Physics2D.OverlapAreaAll(him + new Vector2(-iceReach, -1f), him + new Vector2(iceReach, 0.2f), LayerMask.GetMask("Ground")))
        {
            if (floor.GetComponent<Slippery>() != null) // ice already
                continue;
            floors.Add(floor.gameObject.AddComponent<Slippery>());
            art.UnionWith((floor.transform.parent != null ? floor.transform.parent : floor.transform).GetComponentsInChildren<SpriteRenderer>());
        }
        Dictionary<SpriteRenderer, Color> was = art.ToDictionary(r => r, r => r.color);
        foreach (SpriteRenderer r in art)
            r.color = iceColor;
        yield return new WaitForSeconds(lasts);
        foreach (Slippery ice in floors)
            Destroy(ice);
        foreach (var (r, color) in was)
            r.color = color;
        icy = false;
    }

    IEnumerator Stone(Enemy self)
    {
        self.DamageTaken = 0.5f;
        self.Tint = stoneColor;
        yield return new WaitForSeconds(lasts);
        self.DamageTaken = 1f;
        self.Tint = Color.white;
    }
}
