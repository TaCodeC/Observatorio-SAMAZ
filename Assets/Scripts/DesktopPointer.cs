using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// The mouse as a pointer at the sky on a desktop, the counterpart of the Touch controller's beam
/// in the headset: pointing at a star with the cursor counts like pointing at it with the beam
/// (missions, the guided drawing, the tracing game). It is ignored in the headset, outside the view
/// and over a panel, so pressing a menu button never counts as pointing at the sky behind it.
/// </summary>
public static class DesktopPointer
{
    private static readonly List<RaycastResult> UiHits = new List<RaycastResult>();

    /// <summary>Where the mouse cursor is, in screen pixels.</summary>
    public static bool TryGetScreenPosition(out Vector2 position)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            position = mouse.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.mousePresent)
        {
            position = Input.mousePosition;
            return true;
        }
#endif
        position = Vector2.zero;
        return false;
    }

    /// <summary>
    /// The ray from <paramref name="camera"/> through the cursor, when there is a mouse, no
    /// headset, and the cursor is over the view and not over a panel.
    /// </summary>
    public static bool TryGetSkyRay(Camera camera, out Ray ray)
    {
        ray = default;
        if (camera == null || VrRuntime.IsActive || !TryGetScreenPosition(out Vector2 position)
            || !camera.pixelRect.Contains(position) || IsOverUi(position))
        {
            return false;
        }

        ray = camera.ScreenPointToRay(position);
        return true;
    }

    /// <summary>True when a panel (screen or world space) is under <paramref name="screenPosition"/>.</summary>
    public static bool IsOverUi(Vector2 screenPosition)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return false;
        }

        PointerEventData pointer = new PointerEventData(eventSystem) { position = screenPosition };
        UiHits.Clear();
        eventSystem.RaycastAll(pointer, UiHits);
        bool over = UiHits.Count > 0;
        UiHits.Clear();
        return over;
    }
}
