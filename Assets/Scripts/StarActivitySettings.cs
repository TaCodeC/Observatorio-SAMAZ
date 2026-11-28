using System;
using UnityEngine;

/// <summary>Which stars show prominences, eruptions and flares when they are inspected up close.</summary>
public enum StarActivityMode
{
    [InspectorName("Según el tipo de estrella")]
    ByStarType,
    [InspectorName("Todas las estrellas")]
    AllStars,
    [InspectorName("Desactivada")]
    Off
}

/// <summary>
/// How the zoomed star's magnetic activity looks: prominences, eruptions, flares and corona. It is
/// edited in the inspector of <see cref="StarDetailController"/>; changes apply live in Play mode and
/// also reach the Sun drawn in the sky by <see cref="SolarBodyRenderer"/>. The disk and corona
/// shaders share these values, so what stands in front of the disk and above the limb agrees.
/// </summary>
[Serializable]
public sealed class StarActivitySettings
{
    private static readonly int ActivityId = Shader.PropertyToID("_Activity");
    private static readonly int EruptionStrengthId = Shader.PropertyToID("_EruptionStrength");
    private static readonly int FlareStrengthId = Shader.PropertyToID("_FlareStrength");
    private static readonly int ProminenceSizeId = Shader.PropertyToID("_ProminenceSize");
    private static readonly int StrandThicknessId = Shader.PropertyToID("_StrandThickness");
    private static readonly int StrandContrastId = Shader.PropertyToID("_StrandContrast");
    private static readonly int EruptionRateId = Shader.PropertyToID("_EruptionRate");
    private static readonly int ProminenceSiteCountId = Shader.PropertyToID("_ProminenceSiteCount");
    private static readonly int ActivitySpeedId = Shader.PropertyToID("_ActivitySpeed");
    private static readonly int ProminenceBrightnessId = Shader.PropertyToID("_ProminenceBrightness");
    private static readonly int FlareBrightnessId = Shader.PropertyToID("_FlareBrightness");
    private static readonly int EjectionBrightnessId = Shader.PropertyToID("_EjectionBrightness");
    private static readonly int CoronaBrightnessId = Shader.PropertyToID("_CoronaBrightness");
    private static readonly int HaloBrightnessId = Shader.PropertyToID("_HaloBrightness");
    private static readonly int FilamentDarknessId = Shader.PropertyToID("_FilamentDarkness");

    [Tooltip("Qué estrellas muestran protuberancias y erupciones. \"Según el tipo de estrella\" sólo las enanas con convección en la superficie, como el Sol; las calientes y las gigantes no las tienen. \"Todas las estrellas\" las muestra en cualquiera, como demostración.")]
    [SerializeField] private StarActivityMode mode = StarActivityMode.ByStarType;

    [Header("Protuberancias: arcos y hebras")]
    [Tooltip("Brillo de arcos, setos y surtidores.")]
    [SerializeField, Range(0f, 4f)] private float prominenceBrightness = 1f;
    [Tooltip("Tamaño de las protuberancias respecto de la estrella.")]
    [SerializeField, Range(0.25f, 3f)] private float prominenceSize = 1.2f;
    [Tooltip("Grosor de los arcos y de las hebras.")]
    [SerializeField, Range(0.25f, 4f)] private float strandThickness = 1.5f;
    [Tooltip("Qué tan marcadas se ven las hebras trenzadas dentro de cada arco (0 = un tubo liso).")]
    [SerializeField, Range(0f, 1f)] private float strandContrast = 0.7f;
    [Tooltip("Sitios de protuberancias repartidos por la estrella, además de las regiones activas sobre las manchas.")]
    [SerializeField, Range(0, 24)] private int prominenceCount = 12;

    [Header("Erupciones y fulguraciones")]
    [Tooltip("Probabilidad de que un arco termine su ciclo en erupción.")]
    [SerializeField, Range(0f, 1f)] private float eruptionFrequency = 0.45f;
    [Tooltip("Rapidez de los ciclos de actividad: crecer, sostenerse y desvanecerse o hacer erupción.")]
    [SerializeField, Range(0.1f, 4f)] private float activitySpeed = 1f;
    [Tooltip("Brillo del destello de fulguración, de sus cintas sobre el disco y de los arcos post-fulguración.")]
    [SerializeField, Range(0f, 4f)] private float flareBrightness = 1f;
    [Tooltip("Brillo del frente de la eyección de masa coronal.")]
    [SerializeField, Range(0f, 4f)] private float ejectionBrightness = 1f;

    [Header("Corona y disco")]
    [Tooltip("Brillo de la corona blanca: serpentinas, rayos y penachos.")]
    [SerializeField, Range(0f, 4f)] private float coronaBrightness = 1f;
    [Tooltip("Brillo del resplandor pegado al borde del disco.")]
    [SerializeField, Range(0f, 4f)] private float haloBrightness = 1f;
    [Tooltip("Qué tan oscuros se ven los filamentos (protuberancias vistas frente al disco) en su parte más densa.")]
    [SerializeField, Range(0f, 1f)] private float filamentDarkness = 0.3f;

    public StarActivityMode Mode => mode;

    /// <summary>
    /// Writes the look into a disk or corona material; each shader reads the properties it declares.
    /// </summary>
    public void ApplyTo(Material material, StarDetailAppearance appearance)
    {
        ResolveStrengths(appearance, out float activity, out float prominence, out float flare);
        material.SetFloat(ActivityId, activity);
        material.SetFloat(EruptionStrengthId, prominence);
        material.SetFloat(FlareStrengthId, flare);
        material.SetFloat(ProminenceSizeId, prominenceSize);
        material.SetFloat(StrandThicknessId, strandThickness);
        material.SetFloat(StrandContrastId, strandContrast);
        material.SetFloat(EruptionRateId, eruptionFrequency);
        material.SetFloat(ProminenceSiteCountId, prominenceCount);
        material.SetFloat(ActivitySpeedId, activitySpeed);
        material.SetFloat(ProminenceBrightnessId, prominenceBrightness);
        material.SetFloat(FlareBrightnessId, flareBrightness);
        material.SetFloat(EjectionBrightnessId, ejectionBrightness);
        material.SetFloat(CoronaBrightnessId, coronaBrightness);
        material.SetFloat(HaloBrightnessId, haloBrightness);
        material.SetFloat(FilamentDarknessId, filamentDarkness);
    }

    /// <summary>
    /// The activity the shaders get: the star's own, derived from its type, unless the mode shows a
    /// Sun-like level on every star or turns prominences and flares off.
    /// </summary>
    public void ResolveStrengths(StarDetailAppearance appearance, out float activity, out float prominence, out float flare)
    {
        activity = appearance.Activity;
        prominence = appearance.ProminenceStrength;
        flare = appearance.FlareStrength;
        switch (mode)
        {
            case StarActivityMode.AllStars:
                StarDetailAppearance sun = StarDetailAppearanceFactory.CreateSolarAppearance();
                activity = Mathf.Max(activity, sun.Activity);
                prominence = Mathf.Max(prominence, sun.ProminenceStrength);
                flare = Mathf.Max(flare, sun.FlareStrength);
                break;
            case StarActivityMode.Off:
                prominence = 0f;
                flare = 0f;
                break;
        }
    }
}
