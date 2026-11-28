using System;
using UnityEngine;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>
    /// Published naked-eye atmosphere formulas shared by the sky shaders and the tests. The shaders
    /// mirror these expressions in HLSL; keep both copies in sync when a constant changes.
    /// </summary>
    public static class AtmosphericOptics
    {
        /// <summary>Natural moonless zenith sky brightness at a dark site, V band (mag/arcsec²).</summary>
        public const float NaturalZenithSkyBrightness = 21.9f;

        /// <summary>Earth radius and airglow emission height used by the van Rhijn law, km.</summary>
        private const double EarthRadiusKm = 6371d;
        private const double AirglowLayerHeightKm = 90d;

        // Effective wavelengths (µm) assigned to the display's R, G and B channels; G stands for V.
        private const double RedMicrons = 0.61d;
        private const double VisualMicrons = 0.55d;
        private const double BlueMicrons = 0.46d;

        /// <summary>
        /// Kasten and Young (1989) relative optical air mass. Finite at the horizon (≈38),
        /// unlike sec z. Altitudes below the horizon are clamped to it.
        /// </summary>
        public static float RelativeAirMass(float altitudeDegrees)
        {
            double h = Math.Max(0d, Math.Min(90d, altitudeDegrees));
            double sinH = Math.Sin(h * Math.PI / 180d);
            return (float)(1d / (sinH + 0.50572d * Math.Pow(h + 6.07995d, -1.6364d)));
        }

        /// <summary>
        /// Schaefer (1993) V-band extinction coefficient in mag per air mass for a clear night:
        /// Rayleigh scattering (scale height 8.2 km), ozone, and a typical aerosol load
        /// (scale height 1.5 km). Sea level gives ≈0.26; 2,000 m gives ≈0.15.
        /// </summary>
        public static float VisualExtinctionCoefficient(double elevationMeters)
        {
            return (float)ExtinctionCoefficient(VisualMicrons, elevationMeters);
        }

        /// <summary>
        /// Per-channel extinction (mag per air mass) for the display's R, G, B channels.
        /// Rayleigh scales with λ⁻⁴ and aerosols with λ⁻¹·³, so blue light fades first and
        /// low stars redden, as they do in the real sky.
        /// </summary>
        public static Vector3 ExtinctionCoefficientsRgb(double elevationMeters)
        {
            return new Vector3(
                (float)ExtinctionCoefficient(RedMicrons, elevationMeters),
                (float)ExtinctionCoefficient(VisualMicrons, elevationMeters),
                (float)ExtinctionCoefficient(BlueMicrons, elevationMeters)
            );
        }

        /// <summary>
        /// Extinction per kilometre of horizontal path at the observer's elevation (mag/km) for
        /// R, G, B: Rayleigh and aerosol optical depth divided by their scale heights. Ozone is
        /// left out because it sits 20-30 km up. At sea level V gives ≈0.093 mag/km, so the air
        /// between a boat and its 6 km horizon dims distant water by about half a magnitude.
        /// </summary>
        public static Vector3 HorizontalExtinctionPerKilometerRgb(double elevationMeters)
        {
            return new Vector3(
                (float)HorizontalExtinctionPerKilometer(RedMicrons, elevationMeters),
                (float)HorizontalExtinctionPerKilometer(VisualMicrons, elevationMeters),
                (float)HorizontalExtinctionPerKilometer(BlueMicrons, elevationMeters)
            );
        }

        /// <summary>
        /// van Rhijn factor: how much brighter a thin emitting layer at 90 km looks at a given
        /// altitude than at the zenith, from the longer line of sight through it (≈6 at the horizon).
        /// </summary>
        public static float AirglowVanRhijnFactor(float altitudeDegrees)
        {
            double h = Math.Max(0d, Math.Min(90d, altitudeDegrees)) * Math.PI / 180d;
            double ratio = EarthRadiusKm / (EarthRadiusKm + AirglowLayerHeightKm);
            double cosH = Math.Cos(h);
            return (float)(1d / Math.Sqrt(1d - ratio * ratio * cosH * cosH));
        }

        /// <summary>
        /// Naked-eye limiting magnitude for a sky brightness in V mag/arcsec² (Schaefer 1990, in the
        /// form used for Sky Quality Meter readings). 21.9 gives ≈6.6; 18 (suburbs) gives ≈4.
        /// </summary>
        public static float NakedEyeLimitingMagnitude(float skyBrightnessMagPerArcsec2)
        {
            double term = Math.Pow(10d, 4.316d - skyBrightnessMagPerArcsec2 / 5d);
            return (float)(7.93d - 5d * Math.Log10(term + 1d));
        }

        private static double ExtinctionCoefficient(double wavelengthMicrons, double elevationMeters)
        {
            double h = Math.Max(0d, elevationMeters);
            double relative = wavelengthMicrons / VisualMicrons;
            double rayleigh = 0.1066d * Math.Exp(-h / 8200d) * Math.Pow(relative, -4d);
            double aerosol = 0.12d * Math.Exp(-h / 1500d) * Math.Pow(relative, -1.3d);
            return rayleigh + aerosol + OzoneCoefficient(wavelengthMicrons);
        }

        private static double HorizontalExtinctionPerKilometer(double wavelengthMicrons, double elevationMeters)
        {
            double h = Math.Max(0d, elevationMeters);
            double relative = wavelengthMicrons / VisualMicrons;
            double rayleigh = 0.1066d * Math.Exp(-h / 8200d) * Math.Pow(relative, -4d) / 8.2d;
            double aerosol = 0.12d * Math.Exp(-h / 1500d) * Math.Pow(relative, -1.3d) / 1.5d;
            return rayleigh + aerosol;
        }

        /// <summary>Chappuis-band ozone absorption: strongest in yellow-red, weak in blue.</summary>
        private static double OzoneCoefficient(double wavelengthMicrons)
        {
            if (wavelengthMicrons <= BlueMicrons)
            {
                return 0.010d;
            }

            return wavelengthMicrons >= RedMicrons ? 0.032d : 0.031d;
        }
    }
}
