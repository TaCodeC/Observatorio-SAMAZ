using UnityEngine;

/// <summary>
/// The crest's stars breathe: the big four-pointed star swells a little and the two small ones
/// twinkle, each at its own phase. It is the panels' only motion of their own, so it stays slow
/// and small. The stars sit on their own nested canvas (UiTheme.AddCrestStars), so scaling them
/// rebuilds three images, not the whole menu.
/// </summary>
[DisallowMultipleComponent]
public sealed class UiTwinkle : MonoBehaviour
{
    [SerializeField] private RectTransform[] stars = new RectTransform[0];
    [Tooltip("Cuánto crece cada estrella (0.06 = 6 %), en el orden de la lista.")]
    [SerializeField] private float[] amounts = new float[0];
    [SerializeField, Min(0.5f)] private float periodSeconds = 3.2f;

    public void Initialize(RectTransform[] twinkling, float[] growth)
    {
        stars = twinkling;
        amounts = growth;
    }

    private void LateUpdate()
    {
        float time = Time.unscaledTime / periodSeconds;
        for (int index = 0; index < stars.Length; index++)
        {
            RectTransform star = stars[index];
            if (star == null)
            {
                continue;
            }

            float amount = index < amounts.Length ? amounts[index] : 0.06f;
            float wave = Mathf.Sin((time + index * 0.37f) * Mathf.PI * 2f);
            float scale = 1f + amount * wave;
            star.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
