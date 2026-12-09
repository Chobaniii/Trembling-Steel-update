using UnityEngine;

/// <summary>
/// A flag that turns from gray to green when the player walks through it. Order says how
/// far into the level it is; touching an earlier flag after a later one does nothing.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Checkpoint : MonoBehaviour
{
    [SerializeField, Tooltip("How far into the level this flag is. Higher = further. Give each flag in a level a different number.")]
    int order = 1;

    [SerializeField] SpriteRenderer flag;
    [SerializeField] Color inactiveColor = new Color(0.55f, 0.55f, 0.58f);
    [SerializeField] Color activeColor = new Color(0.25f, 0.85f, 0.35f);

    public int Order => order;

    void Start() => flag.color = inactiveColor;

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player") || LevelManager.Instance == null)
            return;

        if (LevelManager.Instance.TryActivateCheckpoint(this))
            flag.color = activeColor;
    }
}
