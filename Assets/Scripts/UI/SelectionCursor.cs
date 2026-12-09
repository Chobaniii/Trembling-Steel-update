using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shows a marker (the little sword) next to a menu item while it's selected,
/// like the cursor in an old console menu.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class SelectionCursor : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    [SerializeField] GameObject cursor;

    // Menus get hidden and shown again, so check the current selection whenever this reappears.
    void OnEnable()
    {
        cursor.SetActive(EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject);
    }

    // The selection moving within a menu ticks; a menu opening with one selected doesn't.
    static GameObject left;
    static float leftAt;

    public void OnSelect(BaseEventData eventData)
    {
        cursor.SetActive(true);
        if (left != null && left != gameObject && left.activeInHierarchy && Time.unscaledTime - leftAt < 0.1f)
            Sfx.Play(Sfx.Bank.menuHover, 0.5f, 0.03f);
    }

    public void OnDeselect(BaseEventData eventData)
    {
        cursor.SetActive(false);
        (left, leftAt) = (gameObject, Time.unscaledTime);
    }
}
