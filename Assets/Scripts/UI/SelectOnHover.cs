using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Selects a button when the mouse moves over it, so the mouse and the
/// keyboard/gamepad always agree on which button is highlighted.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class SelectOnHover : MonoBehaviour, IPointerEnterHandler
{
    public void OnPointerEnter(PointerEventData eventData)
    {
        var selectable = GetComponent<Selectable>();
        if (selectable.IsInteractable())
            EventSystem.current.SetSelectedGameObject(gameObject);
    }
}
