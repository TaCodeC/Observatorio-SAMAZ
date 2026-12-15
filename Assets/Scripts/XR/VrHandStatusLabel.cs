using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A small card that floats just above the right controller. In the headset the player looks at
/// the sky, far from the floating menu, so whatever needs an answer right now lives here: the
/// tracing game's hints, a mission's progress and a short confirmation after each button
/// ("Cielo: maya", "Dibujos: sí"). It shows nothing while there is nothing to say.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class VrHandStatusLabel : MonoBehaviour
{
    private const float WidthUnits = 600f;
    private const float Padding = 22f;
    private const float MetersPerUnit = 0.00034f;
    private const int StatusFontSize = 31;
    private const int ToastFontSize = 36;
    private const float FadeSeconds = 0.2f;
    private const float FollowSmoothSeconds = 0.06f;
    // Above the controller, a little towards the eyes, so the beam's start stays visible.
    private const float HeightAboveHandMeters = 0.085f;
    private const float TowardsEyesMeters = 0.03f;

    private Transform head;
    private CanvasGroup group;
    private RectTransform card;
    private Text label;
    private string status = string.Empty;
    private string toast = string.Empty;
    private float toastUntil;
    private bool hasPose;
    private bool pinned;
    private Vector3 smoothedPosition;
    private int shownMissionIndex = -1;
    private bool missionWasCompleted;

    /// <summary>Visible text right now (the toast wins over the status while it lasts).</summary>
    public string ShownText => Time.unscaledTime < toastUntil && toast.Length > 0 ? toast : status;

    public static VrHandStatusLabel Create(Transform parent, Transform viewHead)
    {
        GameObject root = new GameObject("VR Hand Status", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.transform.SetParent(parent, false);
        VrHandStatusLabel statusLabel = root.AddComponent<VrHandStatusLabel>();
        statusLabel.Build(viewHead);
        return statusLabel;
    }

    /// <summary>Persistent line, shown while it is not empty.</summary>
    public void SetStatus(string text)
    {
        status = text ?? string.Empty;
    }

    /// <summary>A short message that replaces the status for <paramref name="seconds"/>.</summary>
    public void ShowToast(string text, float seconds = 2.2f)
    {
        toast = text ?? string.Empty;
        toastUntil = Time.unscaledTime + Mathf.Max(0.1f, seconds);
    }

    /// <summary>
    /// Says what the game needs said right now: the tracing game's hint while tracing, otherwise
    /// a mission's progress while its target is held in view, and a cheer when it is done. A newly
    /// chosen mission is announced, since the menu may be closed or behind the player.
    /// </summary>
    public void UpdateFromGame(ConstellationDrawingController drawing, CelestialMissionController missions)
    {
        string text = string.Empty;
        if (drawing != null && drawing.IsDrawingEnabled)
        {
            text = drawing.StatusMessage;
        }
        else if (missions != null && missions.HasMission && missions.MissionModeActive)
        {
            int missionIndex = missions.ActiveMissionIndex;
            if (missionIndex != shownMissionIndex)
            {
                if (shownMissionIndex >= 0)
                {
                    ShowToast($"Misión: {missions.ActiveMission.title}", 3.5f);
                }

                shownMissionIndex = missionIndex;
                missionWasCompleted = missions.IsCompleted;
            }

            if (missions.IsCompleted && !missionWasCompleted)
            {
                ShowToast($"¡Misión completada! {missions.ActiveMission.title}", 4f);
            }

            missionWasCompleted = missions.IsCompleted;
            float progress = missions.Progress01;
            if (!missions.IsCompleted && progress > 0f)
            {
                text = $"{missions.ActiveMission.title}\n{missions.StatusMessage} {Mathf.RoundToInt(progress * 100f)} %";
            }
        }

        SetStatus(text);
    }

    /// <summary>
    /// For the 2D preview, which has no hand: the card shows its text wherever it is placed
    /// (<see cref="VrDesktopPreview"/> puts it in a corner) and <see cref="Follow"/> no longer moves it.
    /// </summary>
    public void Pin()
    {
        pinned = true;
        hasPose = true;
    }

    /// <summary>Moves the card above the hand whose aim pose is <paramref name="aimRay"/>.</summary>
    public void Follow(Ray aimRay, bool tracked)
    {
        if (head == null || pinned)
        {
            return;
        }

        if (!tracked)
        {
            hasPose = false;
            return;
        }

        Vector3 toEyes = head.position - aimRay.origin;
        toEyes.y = 0f;
        Vector3 target = aimRay.origin + Vector3.up * HeightAboveHandMeters
                         + (toEyes.sqrMagnitude > 1e-6f ? toEyes.normalized * TowardsEyesMeters : Vector3.zero);
        if (!hasPose)
        {
            smoothedPosition = target;
            hasPose = true;
        }
        else
        {
            // A touch of smoothing hides tracking jitter; more would make the text trail the hand.
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / FollowSmoothSeconds);
            smoothedPosition = Vector3.Lerp(smoothedPosition, target, blend);
        }

        transform.SetPositionAndRotation(smoothedPosition, VrPanelPose.FacingRotation(smoothedPosition, head));
    }

    /// <summary>The card itself, which grows with its text inside the canvas.</summary>
    public RectTransform Card => card;

    private void Build(Transform viewHead)
    {
        head = viewHead;
        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 120;
        GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(WidthUnits, 120f);
        root.localScale = Vector3.one * MetersPerUnit;

        GameObject cardObject = new GameObject("Card", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardObject.transform.SetParent(root, false);
        card = cardObject.GetComponent<RectTransform>();
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 0f);
        card.pivot = new Vector2(0.5f, 0f);
        card.sizeDelta = new Vector2(WidthUnits, StatusFontSize * 1.6f);
        Image background = cardObject.GetComponent<Image>();
        // A speech bubble whose tail points down at the controller it talks about.
        UiTheme.StyleBubble(background, 30f, 56f, 26f);
        background.raycastTarget = false;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(card, false);
        label = textObject.GetComponent<Text>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.font = font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        RectTransform textRect = label.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(Padding, Padding * 0.6f);
        textRect.offsetMax = new Vector2(-Padding, -Padding * 0.6f);
    }

    private void LateUpdate()
    {
        if (label == null)
        {
            return;
        }

        bool toastActive = Time.unscaledTime < toastUntil && toast.Length > 0;
        string text = toastActive ? toast : status;
        bool visible = hasPose && !string.IsNullOrEmpty(text);
        if (visible && label.text != text)
        {
            label.text = text;
            label.fontSize = toastActive ? ToastFontSize : StatusFontSize;
            label.fontStyle = toastActive ? FontStyle.Bold : FontStyle.Normal;
            label.color = toastActive ? UiTheme.Accent : UiTheme.TextColor;
            // The card hugs its text: one short line for a toast, a few for the tracing hints.
            float height = Mathf.Max(label.fontSize * 1.6f, label.preferredHeight + Padding * 1.2f);
            card.sizeDelta = new Vector2(WidthUnits, Mathf.Min(300f, height));
        }

        float target = visible ? 1f : 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / FadeSeconds);
    }
}
