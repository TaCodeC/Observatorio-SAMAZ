using System;
using CosineKitty;
using UnityEngine;
using AstronomyEngine = CosineKitty.Astronomy;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>
    /// The Sun and the Moon at one instant, seen from one place, for drawing them and their
    /// eclipses: topocentric directions (with the Moon's parallax of up to a degree, which decides
    /// whether a solar eclipse is total, annular or partial where the player stands), true
    /// angular radii from the day's distances, the direction of the sunlight on the Moon (its
    /// phase) and the Earth's shadow at the Moon's distance (lunar eclipses). Astronomy Engine
    /// throughout, the same ephemeris as the Sun and the clock, so an eclipse shows on the sky
    /// at its real time and place. Directions are J2000 in StellarVaultRenderer's Unity axes
    /// (x = EQJ y, y = EQJ z, z = EQJ x).
    /// </summary>
    public readonly struct SunMoonSky
    {
        public const double SunRadiusKm = 695700.0;
        public const double MoonRadiusKm = 1737.4;
        public const double EarthRadiusKm = 6378.1366;
        // The atmosphere widens the Earth's shadow by about 2 % (Danjon), as eclipse tables do.
        public const double ShadowEnlargement = 1.02;
        // Obliquity of the ecliptic at J2000: the Moon's axis stays within 1.5° of the ecliptic's pole.
        private const double ObliquityDegrees = 23.4392911;

        /// <summary>Topocentric direction of the Sun's centre (J2000, Unity axes).</summary>
        public readonly Vector3 SunDirection;
        /// <summary>Topocentric direction of the Moon's centre (J2000, Unity axes).</summary>
        public readonly Vector3 MoonDirection;
        public readonly float SunAngularRadiusDegrees;
        public readonly float MoonAngularRadiusDegrees;
        /// <summary>Unit vector from the Moon towards the Sun: which half of the Moon is lit.</summary>
        public readonly Vector3 SunlightOnMoon;
        /// <summary>Unit vector from the Earth's centre away from the Sun: the axis of its shadow.</summary>
        public readonly Vector3 ShadowAxis;
        /// <summary>The Moon's centre seen from the Earth's centre, in kilometres.</summary>
        public readonly Vector3 MoonCentreKm;
        /// <summary>Radius of the Earth's umbra and penumbra where the Moon crosses the shadow axis, in kilometres.</summary>
        public readonly float UmbraRadiusKm;
        public readonly float PenumbraRadiusKm;
        /// <summary>Lit fraction of the Moon's disc: 0 at new Moon, 1 at full.</summary>
        public readonly float IlluminatedFraction;

        private SunMoonSky(Vector3 sunDirection, Vector3 moonDirection, float sunRadius, float moonRadius,
            Vector3 sunlightOnMoon, Vector3 shadowAxis, Vector3 moonCentreKm, float umbra, float penumbra, float illuminated)
        {
            SunDirection = sunDirection;
            MoonDirection = moonDirection;
            SunAngularRadiusDegrees = sunRadius;
            MoonAngularRadiusDegrees = moonRadius;
            SunlightOnMoon = sunlightOnMoon;
            ShadowAxis = shadowAxis;
            MoonCentreKm = moonCentreKm;
            UmbraRadiusKm = umbra;
            PenumbraRadiusKm = penumbra;
            IlluminatedFraction = illuminated;
        }

        /// <summary>Angle between the centres of the Sun and the Moon, in degrees.</summary>
        public float SeparationDegrees => Vector3.Angle(SunDirection, MoonDirection);

        /// <summary>How far the Moon's centre lies from the axis of the Earth's shadow, in kilometres.</summary>
        public float MoonDistanceFromShadowAxisKm =>
            Vector3.ProjectOnPlane(MoonCentreKm, ShadowAxis).magnitude;

        /// <summary>The pole of the ecliptic (J2000, Unity axes): the Moon's north is within 1.5° of it.</summary>
        public static Vector3 EclipticNorth
        {
            get
            {
                double obliquity = ObliquityDegrees * Math.PI / 180.0;
                return ToUnity(0.0, -Math.Sin(obliquity), Math.Cos(obliquity)).normalized;
            }
        }

        private static DateTime cachedUtc;
        private static GeoCoordinate cachedLocation;
        private static SunMoonSky cachedSky;
        private static bool hasCachedSky;

        /// <summary>
        /// <see cref="Compute"/> for the last instant and place asked for, computed once: the Sun
        /// and the Moon ask for the same sky frame in the same frame.
        /// </summary>
        public static SunMoonSky ComputeCached(DateTime utc, GeoCoordinate location)
        {
            if (!hasCachedSky || utc != cachedUtc || !location.Equals(cachedLocation))
            {
                cachedSky = Compute(utc, location);
                cachedUtc = utc;
                cachedLocation = location;
                hasCachedSky = true;
            }

            return cachedSky;
        }

        public static SunMoonSky Compute(DateTime utc, GeoCoordinate location)
        {
            AstroTime time = new AstroTime(utc.ToUniversalTime());
            Observer observer = ToObserver(location);
            Equatorial sunTopo = AstronomyEngine.Equator(Body.Sun, time, observer, EquatorEpoch.J2000, Aberration.Corrected);
            Equatorial moonTopo = AstronomyEngine.Equator(Body.Moon, time, observer, EquatorEpoch.J2000, Aberration.Corrected);
            AstroVector sunGeo = AstronomyEngine.GeoVector(Body.Sun, time, Aberration.Corrected);
            AstroVector moonGeo = AstronomyEngine.GeoVector(Body.Moon, time, Aberration.Corrected);

            double km = AstronomyEngine.KM_PER_AU;
            double sunDistanceKm = sunTopo.dist * km;
            double moonDistanceKm = moonTopo.dist * km;
            float sunRadius = (float)(Math.Asin(SunRadiusKm / sunDistanceKm) * 180.0 / Math.PI);
            float moonRadius = (float)(Math.Asin(MoonRadiusKm / moonDistanceKm) * 180.0 / Math.PI);

            Vector3 sunDirection = ToUnity(sunTopo.vec.x, sunTopo.vec.y, sunTopo.vec.z).normalized;
            Vector3 moonDirection = ToUnity(moonTopo.vec.x, moonTopo.vec.y, moonTopo.vec.z).normalized;

            double sx = sunGeo.x * km, sy = sunGeo.y * km, sz = sunGeo.z * km;
            double mx = moonGeo.x * km, my = moonGeo.y * km, mz = moonGeo.z * km;
            double earthSunKm = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            Vector3 sunlightOnMoon = ToUnity(sx - mx, sy - my, sz - mz).normalized;
            Vector3 shadowAxis = ToUnity(-sx, -sy, -sz).normalized;
            Vector3 moonCentreKm = ToUnity(mx, my, mz);

            // The umbra narrows and the penumbra widens with distance behind the Earth, by similar
            // triangles with the Sun's disc.
            double along = Vector3.Dot(moonCentreKm, shadowAxis);
            float umbra = (float)(ShadowEnlargement * (EarthRadiusKm - along * (SunRadiusKm - EarthRadiusKm) / earthSunKm));
            float penumbra = (float)(ShadowEnlargement * (EarthRadiusKm + along * (SunRadiusKm + EarthRadiusKm) / earthSunKm));

            // Phase angle at the Moon between the Sun and the Earth.
            float cosPhase = Vector3.Dot(sunlightOnMoon, -moonCentreKm.normalized);
            float illuminated = 0.5f * (1f + cosPhase);

            return new SunMoonSky(sunDirection, moonDirection, sunRadius, moonRadius,
                sunlightOnMoon, shadowAxis, moonCentreKm, umbra, penumbra, illuminated);
        }

        /// <summary>
        /// The size multiplier shared by the Sun and the Moon on the sky: <paramref name="farScale"/>
        /// (a didactic enlargement, so children see the disc and its detail) while they are apart,
        /// easing to their true sizes as they close in (from 12° to 2° apart), so the geometry of an
        /// eclipse is exact: the Moon covers the Sun, or leaves a ring of it, as it really does there.
        /// </summary>
        public static float DidacticScale(float separationDegrees, float farScale)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 12f, separationDegrees));
            return Mathf.Lerp(1f, Mathf.Max(1f, farScale), t);
        }

        /// <summary>Where the Moon stands in the place's sky (altitude and azimuth in degrees, with refraction).</summary>
        public static void MoonAltitudeAzimuth(DateTime utc, GeoCoordinate location, out double altitude, out double azimuth)
        {
            AstroTime time = new AstroTime(utc.ToUniversalTime());
            Observer observer = ToObserver(location);
            Equatorial equatorial = AstronomyEngine.Equator(Body.Moon, time, observer, EquatorEpoch.OfDate, Aberration.Corrected);
            Topocentric horizon = AstronomyEngine.Horizon(time, observer, equatorial.ra, equatorial.dec, Refraction.Normal);
            altitude = horizon.altitude;
            azimuth = horizon.azimuth;
        }

        /// <summary>The Moon's phase as a child names it ("llena", "cuarto creciente"…), from the Moon's longitude east of the Sun.</summary>
        public static string PhaseName(DateTime utc)
        {
            double angle = AstronomyEngine.MoonPhase(new AstroTime(utc.ToUniversalTime()));
            if (angle < 7.0 || angle >= 353.0) return "nueva";
            if (angle < 83.0) return "creciente";
            if (angle < 97.0) return "cuarto creciente";
            if (angle < 173.0) return "gibosa creciente";
            if (angle < 187.0) return "llena";
            if (angle < 263.0) return "gibosa menguante";
            if (angle < 277.0) return "cuarto menguante";
            return "menguante";
        }

        /// <summary>When the Moon next rises (or sets) at the place, within <paramref name="limitDays"/>.</summary>
        public static bool TryFindMoonRiseOrSet(DateTime utc, GeoCoordinate location, bool rise, double limitDays, out DateTime eventUtc)
        {
            AstroTime found = AstronomyEngine.SearchRiseSet(Body.Moon, ToObserver(location), rise ? Direction.Rise : Direction.Set,
                new AstroTime(utc.ToUniversalTime()), limitDays);
            eventUtc = found != null ? found.ToUtcDateTime() : default;
            return found != null;
        }

        /// <summary>The next full Moon after <paramref name="utc"/>.</summary>
        public static DateTime NextFullMoon(DateTime utc)
        {
            return AstronomyEngine.SearchMoonPhase(180.0, new AstroTime(utc.ToUniversalTime()), 40.0).ToUtcDateTime();
        }

        /// <summary>
        /// The next eclipse that can be seen from <paramref name="location"/> after
        /// <paramref name="utc"/>: a partial or total lunar one with the Moon above the horizon at
        /// its peak (penumbral ones barely show to the eye), or a solar one with the Sun above it. <paramref name="description"/> names it for a child
        /// ("eclipse total de Luna"). False if none comes before <paramref name="limitUtc"/>.
        /// </summary>
        public static bool TryFindNextEclipse(DateTime utc, GeoCoordinate location, DateTime limitUtc, out DateTime peakUtc, out string description)
        {
            Observer observer = ToObserver(location);
            AstroTime start = new AstroTime(utc.ToUniversalTime());
            DateTime lunarPeak = DateTime.MaxValue;
            string lunarKind = null;
            LunarEclipseInfo lunar = AstronomyEngine.SearchLunarEclipse(start);
            for (int tries = 0; tries < 40 && lunar.peak.ToUtcDateTime() < limitUtc; tries++)
            {
                if (lunar.kind == EclipseKind.Partial || lunar.kind == EclipseKind.Total)
                {
                    Equatorial moon = AstronomyEngine.Equator(Body.Moon, lunar.peak, observer, EquatorEpoch.OfDate, Aberration.Corrected);
                    if (AstronomyEngine.Horizon(lunar.peak, observer, moon.ra, moon.dec, Refraction.Normal).altitude > 0.0)
                    {
                        lunarPeak = lunar.peak.ToUtcDateTime();
                        lunarKind = KindName(lunar.kind);
                        break;
                    }
                }

                lunar = AstronomyEngine.NextLunarEclipse(lunar.peak);
            }

            DateTime solarPeak = DateTime.MaxValue;
            string solarKind = null;
            LocalSolarEclipseInfo solar = AstronomyEngine.SearchLocalSolarEclipse(start, observer);
            for (int tries = 0; tries < 40 && solar.peak.time.ToUtcDateTime() < limitUtc; tries++)
            {
                if (solar.kind != EclipseKind.None && solar.peak.altitude > 0.0)
                {
                    solarPeak = solar.peak.time.ToUtcDateTime();
                    solarKind = KindName(solar.kind);
                    break;
                }

                solar = AstronomyEngine.NextLocalSolarEclipse(solar.peak.time, observer);
            }

            bool lunarFirst = lunarPeak <= solarPeak;
            peakUtc = lunarFirst ? lunarPeak : solarPeak;
            description = lunarFirst ? (lunarKind == null ? null : $"eclipse {lunarKind} de Luna") : $"eclipse {solarKind} de Sol";
            return peakUtc < limitUtc && description != null;
        }

        /// <summary>Solar eclipses seen from the place between two instants (the Sun above the horizon at the peak), with their kind.</summary>
        public static System.Collections.Generic.List<(DateTime PeakUtc, string Kind)> SolarEclipsesSeenFrom(GeoCoordinate location, DateTime fromUtc, DateTime toUtc)
        {
            var found = new System.Collections.Generic.List<(DateTime, string)>();
            Observer observer = ToObserver(location);
            LocalSolarEclipseInfo eclipse = AstronomyEngine.SearchLocalSolarEclipse(new AstroTime(fromUtc.ToUniversalTime()), observer);
            for (int tries = 0; tries < 200; tries++)
            {
                DateTime peak = eclipse.peak.time.ToUtcDateTime();
                if (peak >= toUtc)
                {
                    break;
                }

                if (eclipse.kind != EclipseKind.None && eclipse.peak.altitude > 0.0)
                {
                    found.Add((peak, KindName(eclipse.kind)));
                }

                eclipse = AstronomyEngine.NextLocalSolarEclipse(eclipse.peak.time, observer);
            }

            return found;
        }

        /// <summary>Partial and total lunar eclipses seen from the place between two instants (the Moon up at the peak).</summary>
        public static System.Collections.Generic.List<(DateTime PeakUtc, string Kind)> LunarEclipsesSeenFrom(GeoCoordinate location, DateTime fromUtc, DateTime toUtc)
        {
            var found = new System.Collections.Generic.List<(DateTime, string)>();
            Observer observer = ToObserver(location);
            LunarEclipseInfo eclipse = AstronomyEngine.SearchLunarEclipse(new AstroTime(fromUtc.ToUniversalTime()));
            for (int tries = 0; tries < 400; tries++)
            {
                DateTime peak = eclipse.peak.ToUtcDateTime();
                if (peak >= toUtc)
                {
                    break;
                }

                if (eclipse.kind == EclipseKind.Partial || eclipse.kind == EclipseKind.Total)
                {
                    Equatorial moon = AstronomyEngine.Equator(Body.Moon, eclipse.peak, observer, EquatorEpoch.OfDate, Aberration.Corrected);
                    if (AstronomyEngine.Horizon(eclipse.peak, observer, moon.ra, moon.dec, Refraction.Normal).altitude > 0.0)
                    {
                        found.Add((peak, KindName(eclipse.kind)));
                    }
                }

                eclipse = AstronomyEngine.NextLunarEclipse(eclipse.peak);
            }

            return found;
        }

        /// <summary>Every full Moon between two instants.</summary>
        public static System.Collections.Generic.List<DateTime> FullMoons(DateTime fromUtc, DateTime toUtc)
        {
            var found = new System.Collections.Generic.List<DateTime>();
            DateTime search = fromUtc.ToUniversalTime();
            for (int tries = 0; tries < 30; tries++)
            {
                DateTime full = NextFullMoon(search);
                if (full >= toUtc)
                {
                    break;
                }

                found.Add(full);
                search = full.AddDays(2.0);
            }

            return found;
        }

        private static string KindName(EclipseKind kind)
        {
            switch (kind)
            {
                case EclipseKind.Total: return "total";
                case EclipseKind.Annular: return "anular";
                case EclipseKind.Penumbral: return "penumbral";
                default: return "parcial";
            }
        }

        private static Observer ToObserver(GeoCoordinate location)
        {
            return new Observer(location.LatitudeDegrees, location.LongitudeDegrees, location.ElevationMeters);
        }

        private static Vector3 ToUnity(double x, double y, double z)
        {
            return new Vector3((float)y, (float)z, (float)x);
        }
    }
}
