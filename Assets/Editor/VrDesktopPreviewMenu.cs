using UnityEditor;

/// <summary>
/// SAMAZ ▸ Vista VR en 2D: shows the headset's panels flat on the Game view in Play Mode (see
/// <see cref="VrDesktopPreview"/>). The choice is remembered per machine in EditorPrefs; F2
/// switches it while playing.
/// </summary>
public static class VrDesktopPreviewMenu
{
    private const string MenuPath = "SAMAZ/Vista VR en 2D (F2 en Play)";

    [MenuItem(MenuPath, false, 100)]
    private static void Toggle()
    {
        if (EditorApplication.isPlaying)
        {
            VrDesktopPreview.Toggle();
            return;
        }

        bool value = !EditorPrefs.GetBool(VrRuntime.DesktopPreviewPrefKey, false);
        VrRuntime.SetDesktopPreviewRequested(value);
        UnityEngine.Debug.Log(value
            ? "Vista VR en 2D activada: al dar Play, los menús del visor aparecen planos en la ventana Game."
            : "Vista VR en 2D desactivada.");
    }

    [MenuItem(MenuPath, true)]
    private static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, EditorPrefs.GetBool(VrRuntime.DesktopPreviewPrefKey, false));
        return true;
    }
}
