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

    /// <summary>EditorPrefs key of the 2D preview of the headset's panels (SAMAZ ▸ Vista VR en 2D).</summary>
    public const string DesktopPreviewPrefKey = "SAMAZ.VistaVr2D";

    private static bool desktopPreviewRequested;

    /// <summary>
    /// The Editor's 2D preview of the headset: with no headset, the panels still take their
    /// headset form (floating menu with tabs, cards, the card above the hand) and
    /// <see cref="VrDesktopPreview"/> lays them out flat on the Game view, where the mouse presses
    /// them. Read when the panels are built; F2 or the SAMAZ menu switches it and reloads the scene.
    /// Never on in a player build.
    /// </summary>
    public static bool DesktopPreview => desktopPreviewRequested && Application.isEditor && !IsActive;

    /// <summary>The 2D preview was asked for (it still stays off while a headset runs).</summary>
    public static bool DesktopPreviewRequested => desktopPreviewRequested;

    /// <summary>
    /// True when the panels take their headset form: in the headset, or in the Editor's 2D
    /// preview. Layout and wording follow this; behaviour that needs a real headset (tracked
    /// raycasters, the beam, head-locked zoom) keeps asking <see cref="IsActive"/>.
    /// </summary>
    public static bool UsesHeadsetUi => IsActive || DesktopPreview || BakingPanels;

    /// <summary>
    /// True while the Editor generates the panels into a scene (SAMAZ ▸ Escenas ▸ Generar paneles
    /// editables): they are built in their headset form, the one every mode then uses.
    /// </summary>
    public static bool BakingPanels { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ReadDesktopPreviewPreference()
    {
#if UNITY_EDITOR
        desktopPreviewRequested = UnityEditor.EditorPrefs.GetBool(DesktopPreviewPrefKey, false);
#else
        desktopPreviewRequested = false;
#endif
    }

    /// <summary>Remembers the 2D preview choice; panels built after this call follow it.</summary>
    public static void SetDesktopPreviewRequested(bool value)
    {
        desktopPreviewRequested = value;
#if UNITY_EDITOR
        UnityEditor.EditorPrefs.SetBool(DesktopPreviewPrefKey, value);
#endif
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
        "Grip sobre un panel: moverlo · Palanca: girar",
    };
}
