using UnityEngine;

/// <summary>
/// A drawer that slides out from behind a panel's side: <see cref="Open"/> switches it on and
/// slides it from its hidden place (tucked behind the panel) to its open place while it fades
/// in; <see cref="Close"/> slides it back and switches it off at the end. Used by the floating
/// menu's list of acts, which opens to the right of the menu.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public sealed class UiDrawer : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float openSeconds = 0.38f;
    [SerializeField, Min(0.05f)] private float closeSeconds = 0.24f;
    [Tooltip("Posición abierta (anchoredPosition).")]
    [SerializeField] private Vector2 openPlace;
    [Tooltip("Posición escondida detrás del panel.")]
    [SerializeField] private Vector2 hiddenPlace;

    private float progress;
    private int direction;

    public bool IsOpen => direction > 0 || (direction == 0 && gameObject.activeSelf && progress >= 1f);

    public void Initialize(Vector2 open, Vector2 hidden)
    {
        openPlace = open;
        hiddenPlace = hidden;
        progress = 0f;
        direction = 0;
        Apply();
    }

    public void Open()
    {
        if (!gameObject.activeSelf)
        {
            progress = 0f;
            gameObject.SetActive(true);
        }

        direction = 1;
        Apply();
    }

    public void Close()
    {
        if (!gameObject.activeSelf)
        {
            return;
        }

        if (!Application.isPlaying)
        {
            progress = 0f;
            direction = 0;
            Apply();
            gameObject.SetActive(false);
            return;
        }

        direction = -1;
    }

    /// <summary>Closes at once, without the slide (a page change, the menu closing).</summary>
    public void Hide()
    {
        progress = 0f;
        direction = 0;
        Apply();
        gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (direction == 0)
        {
            return;
        }

        float seconds = direction > 0 ? openSeconds : closeSeconds;
        progress = Mathf.Clamp01(progress + direction * Time.unscaledDeltaTime / seconds);
        Apply();
        if (direction > 0 && progress >= 1f)
        {
            direction = 0;
        }
        else if (direction < 0 && progress <= 0f)
        {
            direction = 0;
            gameObject.SetActive(false);
        }
    }

    private void Apply()
    {
        // Out with a soft overshoot, back in plainly.
        float t = progress;
        float eased = direction >= 0
            ? 1f + 2.4f * Mathf.Pow(t - 1f, 3f) + 1.4f * Mathf.Pow(t - 1f, 2f)
            : t * t * (3f - 2f * t);
        RectTransform rect = (RectTransform)transform;
        rect.anchoredPosition = Vector2.LerpUnclamped(hiddenPlace, openPlace, eased);
        CanvasGroup group = GetComponent<CanvasGroup>();
        group.alpha = Mathf.Clamp01(t * 1.6f);
        group.interactable = t > 0.6f;
        group.blocksRaycasts = t > 0.05f;
    }
}
