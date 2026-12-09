using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A level's spot on the map: a castle's (its boss) or one of the small yellow ones in
/// front. Open levels glow in Open Color until they're cleared, then show Cleared Color;
/// locked ones (the level before isn't cleared yet) show Locked Color.
/// The spot pulses and shows its name sign while the player stands on it or the
/// mouse hovers over it. Clicking it, or pressing Interact while standing on it,
/// opens the world popup.
///
/// Mouse events come from the Physics 2D Raycaster on the camera hitting this
/// object's trigger collider; the same trigger detects the player standing on it.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class WorldNode : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField, Tooltip("Which level in WorldMapData this spot shows (0 = first).")]
    int worldIndex;

    [SerializeField] SpriteRenderer body;
    [SerializeField, Tooltip("Ring shown while highlighted.")] SpriteRenderer highlight;
    [SerializeField, Tooltip("Halo around open levels not cleared yet, in Open Color.")] SpriteRenderer glow;
    [SerializeField, Tooltip("The name sign, shown while highlighted.")] GameObject labelRoot;
    [SerializeField] Text label;

    [Header("Colors")]
    [SerializeField] Color openColor = new Color(0.3f, 0.62f, 1f);
    [SerializeField] Color lockedColor = new Color(0.86f, 0.2f, 0.22f);
    [SerializeField] Color clearedColor = new Color(0.55f, 0.6f, 0.7f);
    [SerializeField, Tooltip("World 1's, while the keep calls him (see GameProgress.KeepCalls).")] Color callingColor = new Color(1f, 0.84f, 0.26f);

    [Header("Pulse")]
    [SerializeField, Tooltip("Pulses per second, for both the glow and the highlight ring.")] float pulseSpeed = 1.2f;
    [SerializeField, Tooltip("How much the highlight ring grows and shrinks (0.1 = ±10%).")] float pulseAmount = 0.1f;

    bool glowing;
    Color glowColor;
    bool playerNearby;
    bool mouseOver;
    Vector3 highlightBaseScale;

    public int WorldIndex => worldIndex;

    void Start()
    {
        // Name and status come from the data asset, so they're edited in one place.
        ApplyWorld(WorldMapManager.Instance.GetWorld(worldIndex));

        highlightBaseScale = highlight.transform.localScale;
        highlight.enabled = false;
        labelRoot.SetActive(false);
    }

    /// <summary>Shows a level's name and whether it's open or cleared. The map builder also uses this to preview the map.</summary>
    public void ApplyWorld(WorldInfo world)
    {
        bool open = world.IsPlayable, cleared = world.IsCleared, calling = world.SceneToLoad != world.sceneName;
        body.color = calling ? callingColor : !open ? lockedColor : cleared ? clearedColor : openColor;
        glowing = calling || open && !cleared;
        glowColor = calling ? callingColor : openColor;
        glow.enabled = glowing;
        label.text = world.displayName;
    }

    void Update()
    {
        float wave = Mathf.Sin(Time.time * pulseSpeed * 2f * Mathf.PI); // -1..1

        // The levels still to play "light up": the halo fades in and out.
        if (glowing)
            glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0.55f + 0.45f * wave);

        bool highlighted = playerNearby || mouseOver;
        highlight.enabled = highlighted;
        if (labelRoot.activeSelf != highlighted)
            labelRoot.SetActive(highlighted);
        if (highlighted)
            highlight.transform.localScale = highlightBaseScale * (1f + wave * pulseAmount);
    }

    /// <summary>It bursts in: a level just cleared or opened (see WorldMapManager), the keep calling (FinaleIntro).</summary>
    public IEnumerator Burst()
    {
        for (float t = 0f; t < 0.4f; t += Time.deltaTime)
        {
            transform.localScale = Vector3.one * (1f + Mathf.Sin(t / 0.4f * Mathf.PI) * 0.6f);
            yield return null;
        }
        transform.localScale = Vector3.one;
    }

    // Not for the spot he's put on as the map opens.
    static void Hover()
    {
        if (Time.timeSinceLevelLoad > 0.5f)
            Sfx.Play(Sfx.Bank.nodeHover, 0.45f, 0.03f);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        mouseOver = true;
        Hover();
    }
    public void OnPointerExit(PointerEventData eventData) => mouseOver = false;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            WorldMapManager.Instance.OpenWorld(worldIndex);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.TryGetComponent(out WorldMapPlayer player))
        {
            playerNearby = true;
            player.EnterNode(this);
            Hover();
        }
    }

    void OnTriggerExit2D(Collider2D other)
    {
        if (other.TryGetComponent(out WorldMapPlayer player))
        {
            playerNearby = false;
            player.ExitNode(this);
        }
    }
}
