using UnityEngine;

/// <summary>
/// Opens the text box when the knight walks past. To add one, duplicate a text box under
/// Dialogue in the level's hierarchy, move it to where it should open, and type its pages
/// into Pages: each entry is one box of text.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class DialogueTrigger : MonoBehaviour
{
    [SerializeField, TextArea(2, 4), Tooltip("Each entry is one page of the text box. A \"* \" goes in front of each.")]
    string[] pages = { "..." };

    [SerializeField, Tooltip("Show it only the first time he walks past.")]
    bool onlyOnce = true;

    bool shown;

    // When added by hand: a tall, thin trigger he can't walk past without touching.
    void Reset()
    {
        var trigger = GetComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(0.5f, 12f);
        trigger.offset = new Vector2(0f, 4f);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if ((shown && onlyOnce) || !other.CompareTag("Player") || DialogueBox.Instance == null)
            return;

        shown = true;
        DialogueBox.Instance.Show(pages);
    }

    // A yellow post in the Scene view marks where each text box opens.
    void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position + Vector3.down * 0.5f, transform.position + Vector3.up * 3f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 3f, 0.2f);
    }
}
