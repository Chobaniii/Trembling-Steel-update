using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Keeps a UI element selected so keyboard and gamepad never get "stuck".
/// Clicking empty space with the mouse normally clears the selection, after
/// which the arrow keys do nothing. This puts the last selection back.
/// Put it on the EventSystem.
/// </summary>
public class KeepSelection : MonoBehaviour
{
    GameObject lastSelected;

    void Update()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return;

        GameObject selected = eventSystem.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy)
            lastSelected = selected;
        else if (lastSelected != null && lastSelected.activeInHierarchy)
            eventSystem.SetSelectedGameObject(lastSelected);
    }
}
