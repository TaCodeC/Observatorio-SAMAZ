using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Connects a button to what it does. At runtime the connection is a plain listener; while the
/// Editor generates the panels into a scene (SAMAZ ▸ Escenas ▸ Generar paneles editables) it is a
/// persistent call instead, saved with the scene and shown in the button's On Click list, where it
/// can be changed like any other. Persistent calls need a public method of a component, so every
/// action given here is one (with no argument, or one int).
/// </summary>
public static class UiBinding
{
    /// <summary>True while panels are being generated into a scene in the Editor.</summary>
    public static bool Persistent { get; set; }

    public static void OnClick(Button button, UnityAction action)
    {
#if UNITY_EDITOR
        if (Persistent && action.Target is UnityEngine.Object)
        {
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, action);
            return;
        }
#endif
        button.onClick.AddListener(action);
    }

    public static void OnClick(Button button, UnityAction<int> action, int argument)
    {
#if UNITY_EDITOR
        if (Persistent && action.Target is UnityEngine.Object)
        {
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, action, argument);
            return;
        }
#endif
        button.onClick.AddListener(() => action(argument));
    }
}
