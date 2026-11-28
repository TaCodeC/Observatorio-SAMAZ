using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// Reference values for the atmosphere and sky-map formulas shared with the sky shaders.
    /// </summary>
    public sealed class AtmosphereAndSkyMathTests
    {
        private const double Deg = System.Math.PI / 180d;

        [Test]
        public void AirMassMatchesKastenAndYoungReferenceValues()
        {
            Assert.That(AtmosphericOptics.RelativeAirMass(90f), Is.EqualTo(1f).Within(0.001f));
            Assert.That(AtmosphericOptics.RelativeAirMass(30f), Is.EqualTo(1.995f).Within(0.01f));
            Assert.That(AtmosphericOptics.RelativeAirMass(0f), Is.EqualTo(37.9f).Within(0.2f));

            float previous = float.PositiveInfinity;
            for (int altitude = 0; altitude <= 90; altitude++)
            {
                float airMass = AtmosphericOptics.RelativeAirMass(altitude);
                Assert.That(airMass, Is.LessThan(previous), $"La masa de aire debe bajar al subir; falla en {altitude}°.");
                previous = airMass;
            }
        }

        [Test]
        public void ExtinctionIsStrongerInBlueAndWeakerOnHighGround()
        {
            Assert.That(AtmosphericOptics.VisualExtinctionCoefficient(0d), Is.EqualTo(0.258f).Within(0.005f));
            Assert.That(AtmosphericOptics.VisualExtinctionCoefficient(2000d), Is.EqualTo(0.146f).Within(0.005f));

            Vector3 rgb = AtmosphericOptics.ExtinctionCoefficientsRgb(10d);
            Assert.That(rgb.x, Is.LessThan(rgb.y), "El rojo debe extinguirse menos que el verde.");
            Assert.That(rgb.y, Is.LessThan(rgb.z), "El azul debe extinguirse más que el verde.");
            Assert.That(rgb.y, Is.EqualTo(AtmosphericOptics.VisualExtinctionCoefficient(10d)).Within(1e-6f));
        }

        [Test]
        public void AirglowBrightensTowardsTheHorizon()
        {
            Assert.That(AtmosphericOptics.AirglowVanRhijnFactor(90f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(AtmosphericOptics.AirglowVanRhijnFactor(0f), Is.EqualTo(6.01f).Within(0.05f));
        }

        [Test]
        public void LimitingMagnitudeMatchesSkyQualityConversions()
        {
            Assert.That(AtmosphericOptics.NakedEyeLimitingMagnitude(21.9f), Is.EqualTo(6.58f).Within(0.05f));
            Assert.That(AtmosphericOptics.NakedEyeLimitingMagnitude(18f), Is.EqualTo(3.97f).Within(0.05f));
        }

        [Test]
        public void EquirectangularUvFollowsTheNasaSvsConvention()
        {
            AssertUv(0d, 0d, 0.5f, 0.5f);
            AssertUv(90d, 0d, 0.25f, 0.5f);
            AssertUv(270d, 0d, 0.75f, 0.5f);
            AssertUv(0d, 89.999d, 0.5f, 1f);
            AssertUv(0d, -89.999d, 0.5f, 0f);
        }

        [Test]
        public void GalacticLatitudeOfTheCentreAndThePole()
        {
            Vector3 galacticCentre = CelestialSphereMath.RaDecToDirection(266.40499d * Deg, -28.93617d * Deg);
            Vector3 northGalacticPole = CelestialSphereMath.RaDecToDirection(192.85948d * Deg, 27.12825d * Deg);

            Assert.That(CelestialSphereMath.GalacticLatitudeDegrees(galacticCentre), Is.EqualTo(0d).Within(0.1d));
            Assert.That(CelestialSphereMath.GalacticLatitudeDegrees(northGalacticPole), Is.EqualTo(90d).Within(0.05d));
        }

        [Test]
        public void ArcDistanceUsesThePerpendicularInsideAndTheEndpointsOutside()
        {
            Vector3 start = CelestialSphereMath.RaDecToDirection(0d, 0d);
            Vector3 end = CelestialSphereMath.RaDecToDirection(10d * Deg, 0d);

            Assert.That(Distance(3d, 0d, start, end), Is.EqualTo(0f).Within(0.01f));
            Assert.That(Distance(5d, 2d, start, end), Is.EqualTo(2f).Within(0.01f));
            Assert.That(Distance(15d, 0d, start, end), Is.EqualTo(5f).Within(0.01f));
        }

        private static float Distance(double raDegrees, double decDegrees, Vector3 start, Vector3 end)
        {
            Vector3 point = CelestialSphereMath.RaDecToDirection(raDegrees * Deg, decDegrees * Deg);
            return CelestialSphereMath.AngularDistanceToArcDegrees(point, start, end);
        }

        private static void AssertUv(double raDegrees, double decDegrees, float expectedU, float expectedV)
        {
            Vector2 uv = CelestialSphereMath.EquirectangularUv(CelestialSphereMath.RaDecToDirection(raDegrees * Deg, decDegrees * Deg));
            Assert.That(uv.x, Is.EqualTo(expectedU).Within(1e-4f), $"u para α={raDegrees}°, δ={decDegrees}°");
            Assert.That(uv.y, Is.EqualTo(expectedV).Within(1e-4f), $"v para α={raDegrees}°, δ={decDegrees}°");
        }
    }
}
