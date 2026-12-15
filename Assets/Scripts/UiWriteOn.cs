using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Writes a text onto its page: whenever the words change, the letters appear one after the
/// other in reading order, each fading in from slightly bigger, like ink settling on paper. Only
/// the vertices' colours and positions change, so the layout never moves while it writes. Put it
/// on a legacy <see cref="Text"/>; rich text works, since tags draw no letters.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Text))]
public sealed class UiWriteOn : BaseMeshEffect
{
    [Tooltip("Letras por segundo.")]
    [SerializeField, Min(5f)] private float lettersPerSecond = 80f;
    [Tooltip("Cuántas letras tarda cada una en aparecer del todo.")]
    [SerializeField, Min(1f)] private float softness = 5f;

    private string writtenText;
    private float startTime = -1f;
    private int letterCount;

    /// <summary>Writes the current text again from its first letter.</summary>
    public void Restart()
    {
        startTime = Time.unscaledTime;
        if (graphic != null)
        {
            graphic.SetVerticesDirty();
        }
    }

    /// <summary>Shows the whole text at once.</summary>
    public void Complete()
    {
        startTime = -1f;
        if (graphic != null)
        {
            graphic.SetVerticesDirty();
        }
    }

    private void LateUpdate()
    {
        Text text = graphic as Text;
        if (text == null)
        {
            return;
        }

        if (text.text != writtenText)
        {
            writtenText = text.text;
            if (Application.isPlaying && !string.IsNullOrEmpty(writtenText))
            {
                Restart();
            }
        }

        if (startTime >= 0f)
        {
            // Rebuild while writing; stop once the last letter has settled.
            float written = (Time.unscaledTime - startTime) * lettersPerSecond;
            if (written > letterCount + softness + 1f)
            {
                startTime = -1f;
            }

            graphic.SetVerticesDirty();
        }
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive())
        {
            return;
        }

        int quads = vh.currentVertCount / 4;
        letterCount = quads;
        if (startTime < 0f || quads == 0)
        {
            return;
        }

        float written = (Time.unscaledTime - startTime) * lettersPerSecond;
        UIVertex vertex = default;
        for (int quad = 0; quad < quads; quad++)
        {
            float appear = Mathf.Clamp01((written - quad) / softness);
            if (appear >= 1f)
            {
                continue;
            }

            // Each letter grows from 1.35 times its size around its own centre as it appears.
            Vector3 centre = Vector3.zero;
            for (int corner = 0; corner < 4; corner++)
            {
                vh.PopulateUIVertex(ref vertex, quad * 4 + corner);
                centre += vertex.position;
            }

            centre *= 0.25f;
            float grow = Mathf.Lerp(1.35f, 1f, appear);
            for (int corner = 0; corner < 4; corner++)
            {
                int index = quad * 4 + corner;
                vh.PopulateUIVertex(ref vertex, index);
                vertex.position = centre + (vertex.position - centre) * grow;
                Color32 colour = vertex.color;
                colour.a = (byte)Mathf.RoundToInt(colour.a * appear);
                vertex.color = colour;
                vh.SetUIVertex(vertex, index);
            }
        }
    }
}
