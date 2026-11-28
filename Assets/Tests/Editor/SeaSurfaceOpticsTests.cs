using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// Reference values for the night-sea model behind the ocean variant of SkyBackgroundURP.
    /// </summary>
    public sealed class SeaSurfaceOpticsTests
    {
        [Test]
        public void WaterReflectsTwoPercentHeadOnAndEverythingAtGrazingIncidence()
        {
            Assert.That(SeaSurfaceOptics.SchlickFresnel(1f), Is.EqualTo(0.0211f).Within(1e-4f));
            Assert.That(SeaSurfaceOptics.SchlickFresnel(0f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(SeaSurfaceOptics.SchlickFresnel(0.5f), Is.EqualTo(0.0517f).Within(0.002f));
        }

        [Test]
        public void SlopeVarianceFollowsCoxAndMunk()
        {
            Assert.That(SeaSurfaceOptics.MeanSquareSlope(0f), Is.EqualTo(0.003f).Within(1e-6f));
            Assert.That(SeaSurfaceOptics.MeanSquareSlope(10f), Is.EqualTo(0.0542f).Within(1e-5f));
        }

        [Test]
        public void SeaHorizonDipFromADeckIsAFewArcminutes()
        {
            Assert.That(SeaSurfaceOptics.HorizonDipDegrees(3f), Is.EqualTo(0.0508f).Within(0.001f));
        }

        [Test]
        public void HorizontalExtinctionAtSeaLevelIsAboutATenthOfAMagnitudePerKilometre()
        {
            Vector3 perKilometre = AtmosphericOptics.HorizontalExtinctionPerKilometerRgb(0d);
            Assert.That(perKilometre.y, Is.EqualTo(0.093f).Within(0.002f));
            Assert.That(perKilometre.x, Is.LessThan(perKilometre.y));
            Assert.That(perKilometre.z, Is.GreaterThan(perKilometre.y));
        }

        [Test]
        public void SlopeFieldHasUnitRmsAndTilesWithoutASeam()
        {
            const int size = 128;
            float[] slopeX = new float[size * size];
            float[] slopeZ = new float[size * size];
            SeaSurfaceOptics.GenerateSlopeField(size, 64, 2026, 0f, 35f, slopeX, slopeZ);

            double sumSquares = 0d;
            for (int index = 0; index < slopeX.Length; index++)
            {
                sumSquares += slopeX[index] * slopeX[index] + slopeZ[index] * slopeZ[index];
            }

            Assert.That(System.Math.Sqrt(sumSquares / slopeX.Length), Is.EqualTo(1d).Within(1e-3d));

            // Crossing the tile edge must look like any other step between neighbouring texels.
            double interior = 0d;
            double seam = 0d;
            for (int z = 0; z < size; z++)
            {
                interior += Mathf.Abs(slopeX[z * size + 1] - slopeX[z * size]);
                seam += Mathf.Abs(slopeX[z * size] - slopeX[z * size + size - 1]);
            }

            Assert.That(seam / interior, Is.InRange(0.5d, 1.5d), "El borde del mosaico de olas no debe notarse.");
        }
    }
}
