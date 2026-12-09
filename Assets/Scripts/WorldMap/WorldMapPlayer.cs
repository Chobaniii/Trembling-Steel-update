using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player on the world map: free 8-direction movement, his chibi walking the way
/// he's going (a gentle bob while he stands still), and Interact to open the world
/// he's standing on.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class WorldMapPlayer : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] InputActionReference moveAction;
    [SerializeField] InputActionReference interactAction;

    [Header("Movement")]
    [SerializeField, Tooltip("Walking speed in units per second.")] float moveSpeed = 3.5f;
    [SerializeField, Tooltip("How fast he reaches full speed and stops (units/s²).")] float acceleration = 30f;

    [Header("Look")]
    [SerializeField, Tooltip("The walk cycle for each direction, in order. The first frame of each also shows while he stands facing that way.")]
    Sprite[] walkDown, walkLeft, walkUp, walkRight;
    [SerializeField, Tooltip("Walk frames per second.")] float walkFramesPerSecond = 8f;
    [SerializeField, Tooltip("Scale applied to the sprite.")] float spriteScale = 1f;
    [SerializeField, Tooltip("The child renderer that shows the sprite (it bobs, the body doesn't).")]
    SpriteRenderer spriteRenderer;

    [Header("Bob")]
    [SerializeField, Tooltip("How high the bob goes while he stands still, in units.")] float bobHeight = 0.04f;
    [SerializeField, Tooltip("Bobs per second while standing still.")] float bobSpeed = 1.2f;

    Rigidbody2D body;
    Vector2 moveInput;
    WorldNode nearbyNode;
    float bobPhase;
    float walkTime;   // seconds he's been walking, for the walk cycle
    Sprite[] facing;  // the walk cycle for the way he's facing
    int stepFrame = -1;

    void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        facing = walkDown;
        ApplySprite();
    }

    // Also runs in the editor whenever a value changes, so a new sprite shows up immediately.
    void OnValidate() => ApplySprite();

    void OnEnable()
    {
        moveAction.action.Enable();
        interactAction.action.Enable();
    }

    void Update()
    {
        WorldMapManager manager = WorldMapManager.Instance;
        bool canAct = !manager.IsPopupOpen && !manager.InCutscene && !SceneLoader.Instance.IsLoading;

        moveInput = canAct ? Vector2.ClampMagnitude(moveAction.action.ReadValue<Vector2>(), 1f) : Vector2.zero;

        if (canAct && interactAction.action.WasPressedThisFrame() && !manager.PopupJustClosed)
        {
            if (nearbyNode != null)
                manager.OpenWorld(nearbyNode.WorldIndex);
            else
                Sfx.Play(Sfx.Bank.menuError, 0.6f, 0.02f); // no level here
        }

        UpdateLook();
    }

    void FixedUpdate()
    {
        body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, moveInput * moveSpeed, acceleration * Time.fixedDeltaTime);
    }

    // Walking faces the way he's mostly going and plays that direction's cycle, standing on
    // the ground; standing still shows its first frame with a gentle bob.
    void UpdateLook()
    {
        bool walking = moveInput.sqrMagnitude > 0.01f;
        if (walking)
            facing = Mathf.Abs(moveInput.x) > Mathf.Abs(moveInput.y) ? (moveInput.x < 0f ? walkLeft : walkRight) : (moveInput.y > 0f ? walkUp : walkDown);
        walkTime = walking ? walkTime + Time.deltaTime : 0f;
        if (facing != null && facing.Length > 0)
        {
            int frame = (int)(walkTime * walkFramesPerSecond) % facing.Length;
            spriteRenderer.sprite = facing[frame];
            if (walking && frame != stepFrame && (frame == 0 || frame == facing.Length / 2)) // a step at each half of the cycle
                Sfx.Play(Sfx.Bank.mapStep, 0.4f, 0.05f);
            stepFrame = walking ? frame : -1;
        }

        if (!walking)
            bobPhase += Time.deltaTime * bobSpeed * 2f * Mathf.PI;
        float height = walking ? 0f : (Mathf.Sin(bobPhase) + 1f) * 0.5f * bobHeight; // 0..bobHeight, never below the ground
        spriteRenderer.transform.localPosition = new Vector3(0f, height, 0f);
    }

    void ApplySprite()
    {
        if (spriteRenderer == null)
            return;

        if (walkDown != null && walkDown.Length > 0)
            spriteRenderer.sprite = walkDown[0];
        spriteRenderer.transform.localScale = Vector3.one * spriteScale;
    }

    // Called by WorldNode triggers.
    public void EnterNode(WorldNode node) => nearbyNode = node;

    public void ExitNode(WorldNode node)
    {
        if (nearbyNode == node)
            nearbyNode = null;
    }
}
