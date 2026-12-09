using UnityEngine;

/// <summary>
/// The end of the level. Touching it finishes the level (see LevelManager.CompleteLevel).
/// Needs a trigger collider.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class LevelGoal : MonoBehaviour
{
    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player") && LevelManager.Instance != null)
            LevelManager.Instance.CompleteLevel();
    }
}
