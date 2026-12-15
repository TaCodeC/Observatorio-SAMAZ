using System;
using CosineKitty;
using NUnit.Framework;
using AstronomyEngine = CosineKitty.Astronomy;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The Sun and the Moon on the sky (SunMoonSky) recreate real eclipses at their real time and
    /// place, found independently by Astronomy Engine's eclipse searches, and the Moon's phases.
    /// </summary>
    public sealed class SunMoonSkyTests
    {
        private static GeoCoordinate Mazatlan => BuiltInSkyLocations.Get(BuiltInSkyLocation.MazatlanMexico);

        [Test]
        public void TheTotalSolarEclipseOf2024IsTotalInMazatlan()
        {
            GeoCoordinate place = Mazatlan;
            Observer observer = new Observer(place.LatitudeDegrees, place.LongitudeDegrees, place.ElevationMeters);
            LocalSolarEclipseInfo eclipse = AstronomyEngine.SearchLocalSolarEclipse(new AstroTime(new DateTime(2024, 4, 1, 0, 0, 0, DateTimeKind.Utc)), observer);
            Assert.That(eclipse.kind, Is.EqualTo(EclipseKind.Total));
            DateTime peak = eclipse.peak.time.ToUtcDateTime();
            Assert.That(peak.Date, Is.EqualTo(new DateTime(2024, 4, 8)));

            SunMoonSky sky = SunMoonSky.Compute(peak, place);
            // At the peak the Moon's disc covers the whole Sun.
            Assert.That(sky.MoonAngularRadiusDegrees, Is.GreaterThan(sky.SunAngularRadiusDegrees));
            Assert.That(sky.SeparationDegrees + sky.SunAngularRadiusDegrees, Is.LessThan(sky.MoonAngularRadiusDegrees));
            Assert.That(sky.IlluminatedFraction, Is.LessThan(0.01f));
            // Both at their true size there.
            Assert.That(SunMoonSky.DidacticScale(sky.SeparationDegrees, 4.5f), Is.EqualTo(1f));

            // Two hours earlier the Sun was still whole.
            SunMoonSky before = SunMoonSky.Compute(peak.AddHours(-2), place);
            Assert.That(before.SeparationDegrees, Is.GreaterThan(before.SunAngularRadiusDegrees + before.MoonAngularRadiusDegrees));
        }

        [Test]
        public void TheTotalLunarEclipseOfMarch2026PutsTheWholeMoonInTheUmbra()
        {
            LunarEclipseInfo eclipse = AstronomyEngine.SearchLunarEclipse(new AstroTime(new DateTime(2026, 2, 20, 0, 0, 0, DateTimeKind.Utc)));
            Assert.That(eclipse.kind, Is.EqualTo(EclipseKind.Total));
            DateTime peak = eclipse.peak.ToUtcDateTime();
            Assert.That(peak.Date, Is.EqualTo(new DateTime(2026, 3, 3)));

            SunMoonSky sky = SunMoonSky.Compute(peak, Mazatlan);
            Assert.That(sky.MoonDistanceFromShadowAxisKm + (float)SunMoonSky.MoonRadiusKm, Is.LessThan(sky.UmbraRadiusKm));
            Assert.That(sky.UmbraRadiusKm, Is.InRange(4300f, 4900f));
            Assert.That(sky.PenumbraRadiusKm, Is.InRange(7900f, 8600f));
            Assert.That(sky.IlluminatedFraction, Is.GreaterThan(0.99f));

            // A day later the Moon is out of the shadow, penumbra included.
            SunMoonSky after = SunMoonSky.Compute(peak.AddDays(1), Mazatlan);
            Assert.That(after.MoonDistanceFromShadowAxisKm - (float)SunMoonSky.MoonRadiusKm, Is.GreaterThan(after.PenumbraRadiusKm));
        }

        [Test]
        public void TheMoonIsFullOnTheFirstAndNewOnTheSeventeenthOfFebruary2026()
        {
            Assert.That(SunMoonSky.Compute(new DateTime(2026, 2, 1, 22, 0, 0, DateTimeKind.Utc), Mazatlan).IlluminatedFraction, Is.GreaterThan(0.99f));
            Assert.That(SunMoonSky.Compute(new DateTime(2026, 2, 17, 12, 0, 0, DateTimeKind.Utc), Mazatlan).IlluminatedFraction, Is.LessThan(0.01f));
            float quarter = SunMoonSky.Compute(new DateTime(2026, 2, 9, 12, 0, 0, DateTimeKind.Utc), Mazatlan).IlluminatedFraction;
            Assert.That(quarter, Is.InRange(0.3f, 0.7f));
        }

        [Test]
        public void TheNextEclipsesSeenFromMazatlanAreFound()
        {
            DateTime limit = new DateTime(2100, 12, 31, 0, 0, 0, DateTimeKind.Utc);
            Assert.That(SunMoonSky.TryFindNextEclipse(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), Mazatlan, limit, out DateTime solar, out string solarName), Is.True);
            Assert.That(solarName, Is.EqualTo("eclipse total de Sol"));
            Assert.That(solar.Date, Is.EqualTo(new DateTime(2024, 4, 8)));

            Assert.That(SunMoonSky.TryFindNextEclipse(new DateTime(2026, 2, 20, 0, 0, 0, DateTimeKind.Utc), Mazatlan, limit, out DateTime lunar, out string lunarName), Is.True);
            Assert.That(lunarName, Is.EqualTo("eclipse total de Luna"));
            Assert.That(lunar.Date, Is.EqualTo(new DateTime(2026, 3, 3)));

            Assert.That(SunMoonSky.NextFullMoon(new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc)).Date, Is.EqualTo(new DateTime(2026, 2, 1)));
            Assert.That(SunMoonSky.PhaseName(new DateTime(2026, 2, 1, 22, 0, 0, DateTimeKind.Utc)), Is.EqualTo("llena"));
        }

        [Test]
        public void SunAndMoonAreTheirTrueSizeOnlyWhenTheyMeet()
        {
            Assert.That(SunMoonSky.DidacticScale(1f, 4.5f), Is.EqualTo(1f));
            Assert.That(SunMoonSky.DidacticScale(90f, 4.5f), Is.EqualTo(4.5f));
            Assert.That(SunMoonSky.DidacticScale(7f, 4.5f), Is.InRange(1f, 4.5f));
        }
    }
}
