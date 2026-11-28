using System;
using UnityEngine;

/// <summary>
/// Visual parameters derived from the photometric fields currently kept in the local HYG
/// catalogue. These are intentionally presentation values, not a claim about a star's measured
/// surface chemistry or a physically resolved stellar atmosphere.
/// </summary>
public struct StarDetailAppearance
{
    public float EstimatedTemperatureKelvin;
    public float EstimatedRadiusSolarRadii;
    public float VisualDiameter;
    public Color PhotosphereColor;
    public Color ChromosphereColor;
    public float EmissionStrength;
    public float GranulationScale;
    public float GranulationSpeed;
    public float Activity;
    public float ConvectionContrast;
    public float SpotStrength;
    public float FaculaStrength;
    public float LimbDarkening;
    public float ChromosphereStrength;
    public float CoronaIntensity;
    public float HaloStrength;
    public float EnvelopeStrength;
    public float ProminenceStrength;
    public float FlareStrength;
    public float TimeSeed;
}

/// <summary>
/// Keeps the conversion from catalogue photometry to the one-star detail shader in one place.
/// When an enriched HIP/Gaia detail catalogue is introduced, it can replace this estimator while
/// retaining the controller and shader interfaces.
/// </summary>
public static class StarDetailAppearanceFactory
{
    /// <summary>
    /// Radius of the corona shell around a detail star, in stellar radii. The shell mesh only
    /// frames the glow; the corona shader needs the same value to find the star's radius.
    /// </summary>
    public const float CoronaShellRadius = 3f;

    private const float SolarTemperatureKelvin = 5772f;

    public static StarDetailAppearance Create(StellarVaultRenderer.StarInfo starInfo)
    {
        if (IsSolarBody(starInfo))
        {
            return CreateSolarAppearance(ResolveTimeSeed(starInfo));
        }

        float temperature = EstimateTemperatureKelvin(starInfo.ColorIndex, starInfo.SpectralType);
        float radius = EstimateRadiusSolarRadii(starInfo.Luminosity, temperature);
        return CreateFromPhysics(temperature, radius, ResolveTimeSeed(starInfo));
    }

    /// <summary>
    /// The dedicated solar renderer and the close-inspection view share this profile.  It is a
    /// presentation preset for Sol, not a substitute for a scientific solar-imaging dataset.
    /// Keeping it in one place prevents the distant solar sphere and the zoomed sphere from
    /// looking like different stars.
    /// </summary>
    public static StarDetailAppearance CreateSolarAppearance(float timeSeed = 0.23f)
    {
        StarDetailAppearance appearance = CreateFromPhysics(SolarTemperatureKelvin, 1f, Mathf.Repeat(timeSeed, 1f));
        appearance.VisualDiameter = 1.08f;
        // Sunlight is white, but the Sun is known by the golden disk of filtered photographs.
        appearance.PhotosphereColor = new Color(1f, 0.8f, 0.55f, 1f);
        // The Sun near an activity maximum: sunspot groups, faculae and prominences on show.
        appearance.Activity = 0.82f;
        appearance.ProminenceStrength = 0.8f;
        appearance.FlareStrength = 1f;
        return appearance;
    }

    /// <summary>
    /// Maps temperature and estimated radius to what they change on a stellar surface. Hot stars
    /// carry energy by radiation and show smooth disks; below about 7000 K convection reaches the
    /// surface as granulation, whose cells grow as surface gravity falls, from thousands on the Sun
    /// to a handful on a red supergiant.
    /// </summary>
    private static StarDetailAppearance CreateFromPhysics(float temperature, float radius, float timeSeed)
    {
        float logRadius = Mathf.Log10(Mathf.Max(0.05f, radius));
        float logTemperature = Mathf.Log10(Mathf.Clamp(temperature, 2300f, 40000f));
        float convective = 1f - Mathf.InverseLerp(6300f, 7800f, temperature);
        float giant = Mathf.InverseLerp(0.5f, 1.5f, logRadius);
        float supergiant = Mathf.InverseLerp(1.8f, 2.5f, logRadius);
        float cool = Mathf.InverseLerp(6500f, 3200f, temperature);
        float dwarf = 1f - giant;
        Color photosphereColor = Vivid(ColorFromTemperature(temperature));
        // Like a well exposed photograph rather than true surface brightness, which spans three
        // orders of magnitude between a red supergiant and a blue giant. The disk centre stays
        // below the shoulder of the tone curve, so limb darkening remains visible.
        float exposure = Mathf.Clamp(1.05f * Mathf.Pow(temperature / SolarTemperatureKelvin, 0.3f), 0.85f, 1.6f);

        return new StarDetailAppearance
        {
            EstimatedTemperatureKelvin = temperature,
            EstimatedRadiusSolarRadii = radius,
            VisualDiameter = Mathf.Lerp(0.82f, 1.55f, Mathf.InverseLerp(-1.3f, 2.5f, logRadius)),
            PhotosphereColor = photosphereColor,
            // H-alpha with a little H-beta: the pink of the chromosphere in eclipse photographs.
            ChromosphereColor = new Color(1f, 0.3f, 0.38f, 1f),
            EmissionStrength = exposure,
            GranulationScale = logRadius < 1.5f
                ? Mathf.Lerp(34f, 12f, Mathf.InverseLerp(0f, 1.5f, logRadius))
                : Mathf.Lerp(12f, 3.5f, Mathf.InverseLerp(1.5f, 2.5f, logRadius)),
            GranulationSpeed = Mathf.Lerp(Mathf.Lerp(0.22f, 0.07f, giant), 0.03f, supergiant),
            // Radiative stars keep a faint mottling, so their disk never looks like a flat decal.
            ConvectionContrast = Mathf.Max(0.025f, convective * Mathf.Lerp(Mathf.Lerp(0.15f, 0.12f, giant), 0.3f, supergiant) * Mathf.Lerp(1f, 1.15f, cool)),
            // Spots, faculae and prominences need a fast-rotating convective dwarf; evolved giants
            // rotate slowly and show little magnetic activity.
            Activity = convective * Mathf.Lerp(0.08f, 0.6f, dwarf),
            SpotStrength = convective * dwarf * 0.85f,
            FaculaStrength = convective * dwarf * 0.5f,
            ProminenceStrength = convective * dwarf * 0.7f,
            FlareStrength = convective * dwarf * 0.8f,
            // Power-law coefficient for green light: near the Sun's observed value, weaker for hot stars.
            LimbDarkening = Mathf.Lerp(0.86f, 0.52f, Mathf.InverseLerp(3.544f, 4.477f, logTemperature)),
            ChromosphereStrength = convective * 0.35f * (1f - giant * 0.6f) * (1f - supergiant * 0.7f),
            CoronaIntensity = Mathf.Lerp(Mathf.Lerp(0.25f, 0.12f, giant), 0.06f, supergiant) * Mathf.Lerp(0.35f, 1f, convective),
            // Scattered light starts a little below the brightness of the limb itself; any brighter
            // and the darkened limb would read as a drawn outline.
            HaloStrength = 0.2f * exposure,
            EnvelopeStrength = cool * Mathf.Max(giant * 0.04f, supergiant * 0.14f),
            TimeSeed = timeSeed
        };
    }

    /// <summary>
    /// The kind of star, named the way an astronomy class would: colour from the spectral class
    /// and size from the luminosity class in the catalogue (or the estimated radius when the
    /// catalogue has none), e.g. "enana amarilla" for G2V or "supergigante roja" for M2Ib.
    /// </summary>
    public static string DescribeStarType(StellarVaultRenderer.StarInfo starInfo, StarDetailAppearance appearance)
    {
        string spectralType = starInfo.SpectralType?.Trim() ?? string.Empty;
        char spectralClass = GetSpectralClass(spectralType);
        if (spectralClass == '\0')
        {
            spectralClass = SpectralClassFromTemperature(appearance.EstimatedTemperatureKelvin);
        }

        string colour = spectralClass switch
        {
            'O' or 'B' => "azul",
            'A' => "blanca",
            'F' => "blanco-amarilla",
            'G' => "amarilla",
            'K' => "naranja",
            _ => "roja"
        };

        string kind;
        switch (GetLuminosityClass(spectralType, appearance.EstimatedRadiusSolarRadii))
        {
            case LuminosityClass.Supergiant:
                kind = $"supergigante {colour}";
                break;
            case LuminosityClass.Giant:
                kind = $"gigante {colour}";
                break;
            case LuminosityClass.Subgiant:
                kind = $"subgigante {colour}";
                break;
            default:
                // "Enana blanca" names a stellar remnant, so hot main-sequence stars are spelled out.
                kind = spectralClass == 'G' || spectralClass == 'K' || spectralClass == 'M'
                    ? $"enana {colour}"
                    : $"estrella {colour} de secuencia principal";
                break;
        }

        return kind;
    }

    /// <summary>
    /// Whether the detail view gives the star prominences, and why, following the same physics that
    /// draws them and the mode chosen in <see cref="StarActivitySettings"/>.
    /// </summary>
    public static string DescribeProminences(StarDetailAppearance appearance, StarActivitySettings settings)
    {
        StarActivityMode mode = settings != null ? settings.Mode : StarActivityMode.ByStarType;
        if (mode == StarActivityMode.Off)
        {
            return "desactivadas en la configuración";
        }

        float activity = appearance.Activity;
        settings?.ResolveStrengths(appearance, out activity, out _, out _);
        string amount = activity >= 0.5f
            ? "sí, muchas — arcos, hebras, surtidores y erupciones"
            : "sí, pocas — sobre sus regiones activas";
        // Below these the shaders draw loops too faint to notice.
        if (appearance.ProminenceStrength >= 0.15f && appearance.Activity >= 0.15f)
        {
            return amount;
        }

        string reason;
        if (appearance.EstimatedTemperatureKelvin >= 7400f)
        {
            reason = "es caliente: sin convección en su superficie no hay campo magnético que las sostenga";
        }
        else if (appearance.EnvelopeStrength >= 0.05f)
        {
            reason = "su convección forma pocas celdas gigantes y su campo magnético es débil";
        }
        else
        {
            reason = "rota despacio y su campo magnético es débil";
        }

        return mode == StarActivityMode.AllStars
            ? $"sí, por el modo \"Todas las estrellas\"; por su tipo no tendría: {reason}"
            : $"no — {reason}";
    }

    private enum LuminosityClass
    {
        Dwarf,
        Subgiant,
        Giant,
        Supergiant
    }

    /// <summary>
    /// Reads the Yerkes luminosity class that follows the spectral class (V, IV, III, II, Ia, Ib...),
    /// falling back to the estimated radius when the catalogue gives none.
    /// </summary>
    private static LuminosityClass GetLuminosityClass(string spectralType, float radiusSolarRadii)
    {
        int index = 0;
        while (index < spectralType.Length && GetSpectralClass(spectralType[index].ToString()) == '\0')
        {
            index++;
        }

        index = Mathf.Min(index + 1, spectralType.Length);
        while (index < spectralType.Length && (char.IsDigit(spectralType[index]) || spectralType[index] == '.'))
        {
            index++;
        }

        int start = index;
        while (index < spectralType.Length && (spectralType[index] == 'I' || spectralType[index] == 'V'))
        {
            index++;
        }

        string numeral = spectralType.Substring(start, index - start);
        if (numeral.StartsWith("IV"))
        {
            return LuminosityClass.Subgiant;
        }

        if (numeral.StartsWith("V"))
        {
            return LuminosityClass.Dwarf;
        }

        if (numeral.StartsWith("II"))
        {
            return LuminosityClass.Giant;
        }

        if (numeral.StartsWith("I"))
        {
            return LuminosityClass.Supergiant;
        }

        if (radiusSolarRadii >= 100f)
        {
            return LuminosityClass.Supergiant;
        }

        if (radiusSolarRadii >= 10f)
        {
            return LuminosityClass.Giant;
        }

        return radiusSolarRadii >= 2.5f ? LuminosityClass.Subgiant : LuminosityClass.Dwarf;
    }

    private static char SpectralClassFromTemperature(float kelvin)
    {
        if (kelvin >= 10000f)
        {
            return 'B';
        }

        if (kelvin >= 7500f)
        {
            return 'A';
        }

        if (kelvin >= 6000f)
        {
            return 'F';
        }

        if (kelvin >= 5200f)
        {
            return 'G';
        }

        return kelvin >= 3700f ? 'K' : 'M';
    }

    /// <summary>
    /// A bright disk is compressed towards white by tone mapping, which leaves a K or M star
    /// looking cream instead of orange. Deepening the chromaticity beforehand keeps the colour
    /// the star shows to the eye; only the zoomed star uses it, never the catalogue points.
    /// The boost is proportional, so near-white F and G stars stay white, and gentler on blue,
    /// which the eye already reads as bluish-white rather than sky blue.
    /// </summary>
    private static Color Vivid(Color color)
    {
        Color.RGBToHSV(color, out float hue, out float saturation, out float value);
        float boost = hue > 0.4f && hue < 0.8f ? 1.25f : 1.6f;
        return Color.HSVToRGB(hue, Mathf.Min(1f, saturation * boost), value);
    }

    /// <summary>
    /// Approximation from B-V colour index. If HYG has no colour value, the broad spectral class
    /// provides a conservative visual fallback.
    /// </summary>
    public static float EstimateTemperatureKelvin(float colorIndex, string spectralType)
    {
        if (IsFinite(colorIndex))
        {
            float bv = Mathf.Clamp(colorIndex, -0.4f, 2f);
            return Mathf.Clamp(
                4600f * ((1f / (0.92f * bv + 1.7f)) + (1f / (0.92f * bv + 0.62f))),
                2300f,
                40000f
            );
        }

        switch (GetSpectralClass(spectralType))
        {
            case 'O': return 30000f;
            case 'B': return 15000f;
            case 'A': return 8500f;
            case 'F': return 6750f;
            case 'G': return 5750f;
            case 'K': return 4500f;
            case 'M': return 3200f;
            default: return SolarTemperatureKelvin;
        }
    }

    /// <summary>
    /// Stefan-Boltzmann rearrangement in solar units: R/Rsun = sqrt(L/Lsun) * (Tsun/T)^2.
    /// It is an estimator because HYG's B-V-derived temperature is not a direct measurement.
    /// </summary>
    public static float EstimateRadiusSolarRadii(float luminositySolar, float temperatureKelvin)
    {
        if (!HasPositiveFiniteValue(luminositySolar) || !HasPositiveFiniteValue(temperatureKelvin))
        {
            return 1f;
        }

        float radius = Mathf.Sqrt(luminositySolar) * Mathf.Pow(SolarTemperatureKelvin / temperatureKelvin, 2f);
        return Mathf.Clamp(radius, 0.05f, 1000f);
    }

    public static Color ColorFromColorIndex(float colorIndex)
    {
        return IsFinite(colorIndex)
            ? ColorFromTemperature(EstimateTemperatureKelvin(colorIndex, null))
            : Color.white;
    }

    public static Color ColorFromTemperature(float kelvin)
    {
        float temperature = Mathf.Clamp(kelvin, 1000f, 40000f) / 100f;
        float red;
        float green;
        float blue;

        if (temperature <= 66f)
        {
            red = 255f;
            green = 99.4708025861f * Mathf.Log(temperature) - 161.1195681661f;
            blue = temperature <= 19f ? 0f : 138.5177312231f * Mathf.Log(temperature - 10f) - 305.0447927307f;
        }
        else
        {
            red = 329.698727446f * Mathf.Pow(temperature - 60f, -0.1332047592f);
            green = 288.1221695283f * Mathf.Pow(temperature - 60f, -0.0755148492f);
            blue = 255f;
        }

        return new Color(
            Mathf.Clamp01(red / 255f),
            Mathf.Clamp01(green / 255f),
            Mathf.Clamp01(blue / 255f),
            1f
        );
    }

    private static float ResolveTimeSeed(StellarVaultRenderer.StarInfo starInfo)
    {
        if (IsFinite(starInfo.TwinkleSeed))
        {
            return Mathf.Repeat(starInfo.TwinkleSeed, 1f);
        }

        return Mathf.Repeat(starInfo.HipId * 0.61803398875f, 1f);
    }

    private static bool IsSolarBody(StellarVaultRenderer.StarInfo starInfo)
    {
        return starInfo.HipId < 0
            && starInfo.Magnitude < -10f
            && starInfo.DistanceParsecs <= 0.0001f;
    }

    private static char GetSpectralClass(string spectralType)
    {
        if (string.IsNullOrWhiteSpace(spectralType))
        {
            return '\0';
        }

        for (int index = 0; index < spectralType.Length; index++)
        {
            char candidate = char.ToUpperInvariant(spectralType[index]);
            if (candidate == 'O' || candidate == 'B' || candidate == 'A' || candidate == 'F'
                || candidate == 'G' || candidate == 'K' || candidate == 'M')
            {
                return candidate;
            }
        }

        return '\0';
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool HasPositiveFiniteValue(float value)
    {
        return IsFinite(value) && value > 0f;
    }
}
