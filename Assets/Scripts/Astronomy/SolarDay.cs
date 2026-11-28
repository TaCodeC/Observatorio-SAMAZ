using System;
using CosineKitty;
using AstronomyEngine = CosineKitty.Astronomy;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>How much sunlight there is in the sky, from the Sun's altitude.</summary>
    public enum SkyLight
    {
        /// <summary>The Sun is up.</summary>
        Day,
        /// <summary>Sun 0° to 6° below the horizon (civil twilight): sunset colours, first bright stars.</summary>
        Sunset,
        /// <summary>Sun 6° to 18° below the horizon: the sky is still not fully dark.</summary>
        Twilight,
        /// <summary>Sun more than 18° below the horizon: astronomical night.</summary>
        Night
    }

    /// <summary>
    /// The Sun over one day at one place, for the clock menu: its altitude at any instant, when it
    /// rises and sets, and what kind of light that leaves in the sky. Same ephemeris as
    /// SolarBodyRenderer (Astronomy Engine, apparent position with refraction).
    /// </summary>
    public static class SolarDay
    {
        public const double SunsetAltitudeDegrees = 0d;
        public const double TwilightAltitudeDegrees = -6d;
        public const double NightAltitudeDegrees = -18d;

        /// <summary>Altitude of the Sun's centre above the horizon, in degrees, including refraction.</summary>
        public static double SunAltitudeDegrees(GeoCoordinate location, DateTime utc)
        {
            AstroTime time = new AstroTime(utc.ToUniversalTime());
            Observer observer = ToObserver(location);
            Equatorial equatorial = AstronomyEngine.Equator(Body.Sun, time, observer, EquatorEpoch.OfDate, Aberration.Corrected);
            return AstronomyEngine.Horizon(time, observer, equatorial.ra, equatorial.dec, Refraction.Normal).altitude;
        }

        /// <summary>
        /// Fills <paramref name="altitudes"/> with the Sun's altitude at evenly spaced instants of
        /// the 24 hours that start at <paramref name="startUtc"/> (the first sample is the start).
        /// </summary>
        public static void SampleDay(GeoCoordinate location, DateTime startUtc, float[] altitudes)
        {
            if (altitudes == null || altitudes.Length == 0)
            {
                throw new ArgumentException("Hace falta al menos una muestra.", nameof(altitudes));
            }

            DateTime start = startUtc.ToUniversalTime();
            double step = 24d / altitudes.Length;
            for (int index = 0; index < altitudes.Length; index++)
            {
                altitudes[index] = (float)SunAltitudeDegrees(location, start.AddHours(index * step));
            }
        }

        /// <summary>
        /// The next sunrise or sunset (upper limb on the horizon) within <paramref name="limitDays"/>
        /// of <paramref name="startUtc"/>. False during polar day or polar night.
        /// </summary>
        public static bool TryFindRiseOrSet(GeoCoordinate location, DateTime startUtc, bool rise, double limitDays, out DateTime eventUtc)
        {
            AstroTime found = AstronomyEngine.SearchRiseSet(
                Body.Sun,
                ToObserver(location),
                rise ? Direction.Rise : Direction.Set,
                new AstroTime(startUtc.ToUniversalTime()),
                limitDays);
            if (found == null)
            {
                eventUtc = default;
                return false;
            }

            eventUtc = DateTime.SpecifyKind(found.ToUtcDateTime(), DateTimeKind.Utc);
            return true;
        }

        public static SkyLight Classify(double sunAltitudeDegrees)
        {
            if (sunAltitudeDegrees >= SunsetAltitudeDegrees)
            {
                return SkyLight.Day;
            }

            if (sunAltitudeDegrees >= TwilightAltitudeDegrees)
            {
                return SkyLight.Sunset;
            }

            return sunAltitudeDegrees >= NightAltitudeDegrees ? SkyLight.Twilight : SkyLight.Night;
        }

        private static Observer ToObserver(GeoCoordinate location)
        {
            return new Observer(location.LatitudeDegrees, location.LongitudeDegrees, location.ElevationMeters);
        }
    }
}
