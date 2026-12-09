using UnityEngine;

/// <summary>
/// Kills the player on touch. Used for the pit trigger under the level and for spikes.
/// Needs a trigger collider.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class DeathZone : MonoBehaviour
{
    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player") && LevelManager.Instance != null)
            LevelManager.Instance.KillPlayer();
    }
}
