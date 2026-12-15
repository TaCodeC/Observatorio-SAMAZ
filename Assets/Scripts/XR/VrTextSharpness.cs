using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// In the headset every UI text drawn with the default UI material switches to
/// <c>Observatorio/UiTextSupersampled</c>, which averages four taps of the glyph texture per
/// pixel: the glyphs are rasterised larger than they show and a font texture has no mipmaps, so
/// with one tap the letters' edges came out jagged. Texts are created in many places (the
/// panels baked into the scenes, the cards, the labels on the sky), so it looks for them twice a
/// second instead of asking each of them; a text with its own material keeps it.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrTextSharpness : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/UiTextSupersampled";
    private const float SweepSeconds = 0.5f;

    private Material material;
    private float nextSweepTime;

    private void Awake()
    {
        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null || !shader.isSupported)
        {
            enabled = false;
            return;
        }

        material = new Material(shader) { name = "UI Text (supersampled)" };
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextSweepTime)
        {
            return;
        }

        nextSweepTime = Time.unscaledTime + SweepSeconds;
        Text[] texts = FindObjectsByType<Text>(FindObjectsSortMode.None);
        for (int index = 0; index < texts.Length; index++)
        {
            Text text = texts[index];
            if (text.material == text.defaultMaterial)
            {
                text.material = material;
            }
        }
    }

    private void OnDestroy()
    {
        if (material != null)
        {
            Destroy(material);
        }
    }
}
