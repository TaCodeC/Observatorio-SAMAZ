using UnityEditor;

/// <summary>
/// SAMAZ ▸ Simulador VR: in Play Mode the Game view shows the headset's panels where the headset
/// would put them, the desktop camera playing the head (see <see cref="VrDesktopPreview"/>);
/// SAMAZ ▸ Simulador VR: vista plana lays them flat in their own corners instead. Both choices are
/// remembered per machine in EditorPrefs; F2 and F3 switch them while playing.
/// </summary>
public static class VrDesktopPreviewMenu
{
    private const string MenuPath = "SAMAZ/Simulador VR (F2 en Play)";
    private const string FlatMenuPath = "SAMAZ/Simulador VR: vista plana (F3 en Play)";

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
            ? "Simulador VR activado: al dar Play, los menús aparecen donde estarían en el visor."
            : "Simulador VR desactivado.");
    }

    [MenuItem(MenuPath, true)]
    private static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, EditorPrefs.GetBool(VrRuntime.DesktopPreviewPrefKey, false));
        return true;
    }

    [MenuItem(FlatMenuPath, false, 101)]
    private static void ToggleFlat()
    {
        if (EditorApplication.isPlaying)
        {
            VrDesktopPreview.ToggleFlat();
            return;
        }

        bool value = !EditorPrefs.GetBool(VrRuntime.DesktopPreviewFlatPrefKey, false);
        VrRuntime.SetDesktopPreviewFlat(value);
        UnityEngine.Debug.Log(value
            ? "Simulador VR en vista plana: cada menú en su rincón de la ventana Game."
            : "Simulador VR: los menús donde estarían en el visor.");
    }

    [MenuItem(FlatMenuPath, true)]
    private static bool ToggleFlatValidate()
    {
        Menu.SetChecked(FlatMenuPath, EditorPrefs.GetBool(VrRuntime.DesktopPreviewFlatPrefKey, false));
        return true;
    }
}
