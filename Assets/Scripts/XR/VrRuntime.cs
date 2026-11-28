using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Small entry points shared by the desktop prototype and the headset build. Nothing here
/// depends on a vendor SDK: it only asks Unity's XR module whether a headset display exists.
/// </summary>
public static class VrRuntime
{
    private static readonly List<XRDisplaySubsystem> Displays = new List<XRDisplaySubsystem>();

    /// <summary>
    /// True when an XR display was created for this session (Quest standalone or PC VR). XR
    /// Management starts its loader before the first scene loads, so this is already reliable
    /// in <c>Awake</c>.
    /// </summary>
    public static bool IsActive
    {
        get
        {
            SubsystemManager.GetSubsystems(Displays);
            return Displays.Count > 0;
        }
    }

    public static XRDisplaySubsystem Display
    {
        get
        {
            SubsystemManager.GetSubsystems(Displays);
            return Displays.Count > 0 ? Displays[0] : null;
        }
    }

    /// <summary>
    /// Screen-space overlays are not composited into the headset. In VR the same 1920×1080
    /// layout is shown on a floating panel that follows the head lazily; on desktop this does
    /// nothing, so the prototype's HUD is unchanged.
    /// </summary>
    public static void AdoptHud(GameObject canvasObject, Camera viewCamera)
    {
        if (canvasObject == null || !IsActive || canvasObject.GetComponent<VrHudCanvas>() != null)
        {
            return;
        }

        canvasObject.AddComponent<VrHudCanvas>().Initialize(viewCamera);
    }

    /// <summary>
    /// Safety net for canvases placed in a scene by hand: a root canvas still drawn in screen
    /// space never reaches the headset, so each one becomes a floating panel. Canvases that
    /// already manage their own world-space placement are left alone. Returns how many changed.
    /// </summary>
    public static int AdoptRemainingScreenCanvases(Camera viewCamera)
    {
        if (!IsActive)
        {
            return 0;
        }

        int adopted = 0;
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (canvas == null || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace)
            {
                continue;
            }

            GameObject canvasObject = canvas.gameObject;
            if (canvasObject.GetComponent<VrHudCanvas>() != null || canvasObject.GetComponent<VrFloatingMenu>() != null)
            {
                continue;
            }

            AdoptHud(canvasObject, viewCamera);
            adopted++;
        }

        return adopted;
    }

    /// <summary>
    /// Touch controller map in plain words, for the floating menu's legend: the controller's
    /// name, then lines of buttons. Kept to three short lines per hand so the menu stays within
    /// 30° of the view.
    /// </summary>
    public const string LeftControllerName = "Mando izquierdo";

    /// <summary>See <see cref="LeftControllerName"/>.</summary>
    public static readonly string[] LeftControllerLegend =
    {
        "Menú: abrir o cerrar este menú",
        "X: dibujos · Y: cielo de otra cultura",
        "Gatillo: escuchar · Grip: fijar el panel",
    };

    /// <summary>See <see cref="LeftControllerName"/>.</summary>
    public const string RightControllerName = "Mando derecho";

    /// <summary>See <see cref="LeftControllerName"/>.</summary>
    public static readonly string[] RightControllerLegend =
    {
        "Gatillo: elegir estrella o botón",
        "B: cerrar estrella o deshacer · A: líneas",
        "Grip: pestaña del panel · Palanca: girar",
    };
}
