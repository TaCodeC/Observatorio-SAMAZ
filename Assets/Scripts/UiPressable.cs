using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A game button you press into the panel: the raised button (UiTheme.RaisedButtonSprite, a face
/// on a darker lip) sinks onto its lip while the trigger or the mouse holds it, its words and
/// icon going down with it, and pops back up on release.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class UiPressable : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [SerializeField] private Sprite raised;
    [SerializeField] private Sprite pressed;
    [Tooltip("Cuánto baja al apretarlo, en unidades del canvas.")]
    [SerializeField] private float depth = 6f;

    private bool down;

    public void Initialize(Sprite raisedSprite, Sprite pressedSprite, float sinkUnits)
    {
        raised = raisedSprite;
        pressed = pressedSprite;
        depth = sinkUnits;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Selectable selectable = GetComponent<Selectable>();
        if (selectable != null && !selectable.IsInteractable())
        {
            return;
        }

        SetDown(true);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        SetDown(false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        SetDown(false);
    }

    private void OnDisable()
    {
        SetDown(false);
    }

    private void SetDown(bool value)
    {
        if (down == value)
        {
            return;
        }

        down = value;
        Image image = GetComponent<Image>();
        if (pressed != null && raised != null)
        {
            image.sprite = value ? pressed : raised;
        }

        float shift = value ? -depth : depth;
        foreach (Transform child in transform)
        {
            if (child is RectTransform rect)
            {
                rect.anchoredPosition += new Vector2(0f, shift);
            }
        }
    }
}
