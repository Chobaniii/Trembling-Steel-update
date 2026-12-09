using UnityEngine;

/// <summary>
/// Smoothly follows a target, looks a little ahead in the direction it's running,
/// and never shows anything outside the bounds rectangle.
///
/// With Only Scroll Forward on (the side-scroller), it works like the classic Mario
/// camera: it follows the player to the right but never scrolls back, and the left
/// edge of the screen stops him. Give the bounds the height of the view to keep the
/// camera's height fixed too.
/// </summary>
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(100)] // FixedUpdate after the player's, so the left-edge stop has the last word
public class CameraFollow : MonoBehaviour
{
    [SerializeField] Transform target;

    [Header("Follow")]
    [SerializeField, Tooltip("Roughly how many seconds the camera takes to catch up. Lower = snappier.")]
    float smoothTime = 0.15f;

    [SerializeField, Tooltip("Offset from the target. A positive Y keeps the player below the center of the screen.")]
    Vector2 offset = new Vector2(0f, 1f);

    [SerializeField, Tooltip("Mario style: only scroll right, never back, and stop the player at the screen's left edge.")]
    bool onlyScrollForward;

    [Header("Look-ahead")]
    [SerializeField, Tooltip("How far (in units) the camera looks ahead of the player when he runs sideways. 0 turns it off.")]
    float lookAheadDistance = 1.5f;

    [SerializeField, Tooltip("Seconds the look-ahead takes to swing to the other side when he turns around.")]
    float lookAheadSmoothTime = 0.5f;

    [Header("Bounds")]
    [SerializeField] bool clampToBounds = true;
    [SerializeField, Tooltip("Bottom-left corner of the area the camera may show.")] Vector2 boundsMin = new Vector2(0f, -2f);
    [SerializeField, Tooltip("Top-right corner of the area the camera may show.")] Vector2 boundsMax = new Vector2(40f, 9f);

    Camera cam;
    Rigidbody2D targetBody;
    Vector2 smoothed; // the camera's smooth position, before snapping to whole pixels
    Vector2 velocity;
    float furthestX;  // how far right the camera has scrolled (Only Scroll Forward)
    float lookAhead;
    float lookAheadVelocity;
    float lookDirection; // -1 left, 0 none yet, 1 right

    void Awake()
    {
        cam = GetComponent<Camera>();
        if (target != null)
            targetBody = target.GetComponent<Rigidbody2D>();
    }

    void Start() => SnapToTarget();

    void LateUpdate()
    {
        if (target == null)
            return;

        UpdateLookAhead();
        Vector2 desired = ClampToBounds(DesiredPosition());
        if (onlyScrollForward)
            desired.x = Mathf.Max(desired.x, furthestX);

        smoothed = Vector2.SmoothDamp(smoothed, desired, ref velocity, smoothTime);
        // The side-scroller rises with him, unsmoothed, so a fast jump never takes his head off the top.
        if (onlyScrollForward)
            smoothed.y = Mathf.Max(smoothed.y, target.position.y + offset.y);
        smoothed = ClampToBounds(smoothed);
        MoveTo(smoothed);

        if (onlyScrollForward)
            furthestX = Mathf.Max(furthestX, smoothed.x);
    }

    void FixedUpdate()
    {
        if (onlyScrollForward)
            KeepTargetOnScreen();
    }

    /// <summary>Jumps straight to the target with no smoothing, e.g. right after a respawn.</summary>
    public void SnapToTarget()
    {
        if (target == null)
            return;

        lookAhead = 0f;
        lookAheadVelocity = 0f;
        velocity = Vector2.zero;
        smoothed = ClampToBounds(DesiredPosition());
        furthestX = smoothed.x; // a respawn behind the camera scrolls it back
        MoveTo(smoothed);
    }

    /// <summary>
    /// Holds still on an area this wide from this bottom-left corner (a boss arena), zoomed
    /// out to show all of it, but never taller than maxHeight (where its art ends): a window
    /// narrower than that allows pans across it instead.
    /// </summary>
    public void Lock(Vector2 corner, float width, float maxHeight)
    {
        // shortcut: fitted to the window's shape once, when he goes in; resizing the window mid-fight isn't refitted.
        cam.orthographicSize = Mathf.Min(width * 0.5f / cam.aspect, maxHeight * 0.5f);
        boundsMin = corner;
        boundsMax = corner + new Vector2(width, cam.orthographicSize * 2f);
        onlyScrollForward = false;
        SnapToTarget();
    }

    Vector2 DesiredPosition() => (Vector2)target.position + offset + new Vector2(lookAhead, 0f);

    void UpdateLookAhead()
    {
        // Only change direction when the target is clearly moving, so the camera
        // doesn't drift back to center every time the player stops.
        float speedX = targetBody != null ? targetBody.linearVelocity.x : 0f;
        if (Mathf.Abs(speedX) > 0.5f)
            lookDirection = Mathf.Sign(speedX);

        lookAhead = Mathf.SmoothDamp(lookAhead, lookDirection * lookAheadDistance, ref lookAheadVelocity, lookAheadSmoothTime);
    }

    // Like the old Mario games: he can't walk back off the left edge of the screen.
    // Runs just before the physics step and trims his speed so the step ends exactly
    // on the edge. (Moving him back after the step made him shake against it.)
    void KeepTargetOnScreen()
    {
        if (targetBody == null)
            return;

        float leftEdge = transform.position.x - cam.orthographicSize * cam.aspect + 0.25f;
        float nextX = targetBody.position.x + targetBody.linearVelocity.x * Time.fixedDeltaTime;
        if (nextX >= leftEdge)
            return;

        float speedToEdge = (leftEdge - targetBody.position.x) / Time.fixedDeltaTime;
        targetBody.linearVelocity = new Vector2(speedToEdge, targetBody.linearVelocity.y);
    }

    // Snaps to whole screen pixels so pixel art stays crisp while the camera scrolls.
    void MoveTo(Vector2 position)
    {
        float pixel = 2f * cam.orthographicSize / Mathf.Max(1, Screen.height);
        transform.position = new Vector3(Mathf.Round(position.x / pixel) * pixel, Mathf.Round(position.y / pixel) * pixel, transform.position.z);
    }

    Vector2 ClampToBounds(Vector2 position)
    {
        if (!clampToBounds)
            return position;

        // Half the visible area. The Pixel Perfect Camera (where used) changes
        // orthographicSize to match the window, so read it fresh every frame.
        float halfHeight = cam.orthographicSize;
        float halfWidth = halfHeight * cam.aspect;

        position.x = ClampAxis(position.x, boundsMin.x + halfWidth, boundsMax.x - halfWidth);
        position.y = ClampAxis(position.y, boundsMin.y + halfHeight, boundsMax.y - halfHeight);
        return position;
    }

    // If the view is wider than the bounds on this axis, center it instead of clamping.
    static float ClampAxis(float value, float min, float max)
    {
        return min > max ? (min + max) * 0.5f : Mathf.Clamp(value, min, max);
    }

    void OnDrawGizmosSelected()
    {
        if (!clampToBounds)
            return;

        Gizmos.color = Color.cyan;
        Vector2 center = (boundsMin + boundsMax) * 0.5f;
        Gizmos.DrawWireCube(center, boundsMax - boundsMin);
    }
}
