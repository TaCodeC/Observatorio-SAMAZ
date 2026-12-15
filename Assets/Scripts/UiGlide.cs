using UnityEngine;

/// <summary>
/// Moves a small piece of a panel (the sparkle charm on the open tab) to a new place with a soft
/// glide and a little hop, instead of jumping there. <see cref="MoveTo"/> sets the destination.
/// </summary>
[DisallowMultipleComponent]
public sealed class UiGlide : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float seconds = 0.35f;
    [Tooltip("Altura del saltito a mitad del camino, en unidades del canvas.")]
    [SerializeField] private float hop = 26f;

    private Vector2 from;
    private Vector2 to;
    private float startTime = -1f;

    /// <summary>Glides to <paramref name="place"/> (anchoredPosition); jumps when not playing.</summary>
    public void MoveTo(Vector2 place)
    {
        RectTransform rect = (RectTransform)transform;
        if (!Application.isPlaying || !isActiveAndEnabled || (rect.anchoredPosition - place).sqrMagnitude < 0.01f)
        {
            rect.anchoredPosition = place;
            startTime = -1f;
            return;
        }

        from = rect.anchoredPosition;
        to = place;
        startTime = Time.unscaledTime;
    }

    private void LateUpdate()
    {
        if (startTime < 0f)
        {
            return;
        }

        float t = Mathf.Clamp01((Time.unscaledTime - startTime) / seconds);
        float eased = t * t * (3f - 2f * t);
        Vector2 place = Vector2.Lerp(from, to, eased);
        place.y += hop * 4f * t * (1f - t);
        ((RectTransform)transform).anchoredPosition = place;
        if (t >= 1f)
        {
            startTime = -1f;
        }
    }
}
