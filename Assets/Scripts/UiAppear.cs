using UnityEngine;

/// <summary>
/// How a panel arrives: whenever it is switched on (or <see cref="Play"/> is called) it grows
/// from a little smaller, rises into place and fades in, with a small overshoot so it feels
/// placed by hand. A notebook's layers (the page and the board behind the sheet) start stacked
/// under it and fan out to their places, the way the reference pages show their depth. Answers
/// the player's action (a panel opening, a page turning), so it never loops.
///
/// It never stores where the panel rests: each frame it takes back the small drop it added the
/// frame before and adds the new one, so the owner may lay the panel out (even after switching
/// it on, as the builders do) and the motion always ends where the owner put it.
/// </summary>
[DisallowMultipleComponent]
public sealed class UiAppear : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float durationSeconds = 0.32f;
    [Tooltip("Tamaño con el que empieza (1 = no crece).")]
    [SerializeField, Range(0.5f, 1f)] private float fromScale = 0.92f;
    [Tooltip("Cuánto sube al llegar, en unidades del canvas.")]
    [SerializeField] private float rise = 24f;
    [Tooltip("Capas que se abren en abanico desde detrás de la hoja (cuaderno).")]
    [SerializeField] private RectTransform[] layers = new RectTransform[0];
    [SerializeField, HideInInspector] private Vector2[] layerPlaces = new Vector2[0];
    [SerializeField] private CanvasGroup fade;

    private float startTime = -1f;
    private float appliedDrop;

    /// <summary>
    /// Sets the motion. <paramref name="fanLayers"/> are centred on the panel and pushed aside by
    /// their anchored position: the fan opens from the centre to that position.
    /// </summary>
    public void Initialize(float scale, float riseUnits, CanvasGroup group, params RectTransform[] fanLayers)
    {
        fromScale = scale;
        rise = riseUnits;
        fade = group;
        layers = fanLayers ?? new RectTransform[0];
        layerPlaces = new Vector2[layers.Length];
        for (int index = 0; index < layers.Length; index++)
        {
            layerPlaces[index] = layers[index] != null ? layers[index].anchoredPosition : Vector2.zero;
        }
    }

    private void OnEnable()
    {
        Play();
    }

    private void OnDisable()
    {
        Finish();
    }

    /// <summary>Plays the arrival again from the start, from the next frame on.</summary>
    public void Play()
    {
        // Nothing moves here: the panel may still be laid out this frame. LateUpdate starts it.
        startTime = Time.unscaledTime;
    }

    private void LateUpdate()
    {
        if (startTime < 0f)
        {
            return;
        }

        float t = Mathf.Clamp01((Time.unscaledTime - startTime) / durationSeconds);
        Apply(t);
        if (t >= 1f)
        {
            startTime = -1f;
        }
    }

    private void Finish()
    {
        if (startTime < 0f && Mathf.Approximately(appliedDrop, 0f))
        {
            return;
        }

        Apply(1f);
        startTime = -1f;
    }

    private void Apply(float t)
    {
        // Ease out with a slight overshoot for the size, plain ease out for the rest.
        float back = 1f + 2.2f * Mathf.Pow(t - 1f, 3f) + 1.2f * Mathf.Pow(t - 1f, 2f);
        float ease = 1f - Mathf.Pow(1f - t, 3f);
        RectTransform rect = (RectTransform)transform;
        float scale = Mathf.LerpUnclamped(fromScale, 1f, back);
        rect.localScale = new Vector3(scale, scale, 1f);

        float drop = rise * (1f - ease);
        rect.anchoredPosition += new Vector2(0f, appliedDrop - drop);
        appliedDrop = drop;

        if (fade != null)
        {
            fade.alpha = Mathf.Clamp01(t * 2.5f);
        }

        float fan = Mathf.Clamp01((t - 0.15f) / 0.85f);
        fan = 1f - Mathf.Pow(1f - fan, 3f);
        for (int index = 0; index < layers.Length && index < layerPlaces.Length; index++)
        {
            if (layers[index] != null)
            {
                layers[index].anchoredPosition = Vector2.LerpUnclamped(Vector2.zero, layerPlaces[index], fan);
            }
        }
    }
}
