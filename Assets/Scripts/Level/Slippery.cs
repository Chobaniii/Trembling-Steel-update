using UnityEngine;

/// <summary>Ice he slides on: while he stands on it, his grip (PlayerController) is this share of normal.</summary>
public class Slippery : MonoBehaviour
{
    [SerializeField, Range(0.02f, 1f)] float traction = 0.06f;

    public float Traction => traction;
}
