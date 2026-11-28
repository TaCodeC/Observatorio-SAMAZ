using System;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>
    /// Optics of a night sea seen from a boat, shared by SkyBackgroundURP.shader (ocean variant)
    /// and the tests. The shader mirrors <see cref="SchlickFresnel"/>; keep both in sync.
    /// </summary>
    public static class SeaSurfaceOptics
    {
        /// <summary>((n − 1) / (n + 1))² for sea water, n = 1.34.</summary>
        public const float WaterReflectanceAtNormalIncidence = 0.0211f;

        /// <summary>Schlick's approximation of the Fresnel reflectance of water.</summary>
        public static float SchlickFresnel(float cosIncidence)
        {
            double c = Math.Max(0d, Math.Min(1d, cosIncidence));
            return (float)(WaterReflectanceAtNormalIncidence + (1d - WaterReflectanceAtNormalIncidence) * Math.Pow(1d - c, 5d));
        }

        /// <summary>
        /// Cox and Munk (1954) mean square slope of a clean sea surface for a wind speed measured
        /// 12.5 m above it: σ² = 0.003 + 0.00512 U. Calm water at 0 m/s still has σ ≈ 0.055.
        /// </summary>
        public static float MeanSquareSlope(float windSpeedMetersPerSecond)
        {
            return 0.003f + 0.00512f * Math.Max(0f, windSpeedMetersPerSecond);
        }

        /// <summary>
        /// Dip of the sea horizon below the astronomical horizon, with standard refraction
        /// (1.76′ √h). Only 0.05° from a 3 m deck, so the app keeps the horizon at 0°.
        /// </summary>
        public static float HorizonDipDegrees(float eyeHeightMeters)
        {
            return (float)(1.76d / 60d * Math.Sqrt(Math.Max(0d, eyeHeightMeters)));
        }

        /// <summary>
        /// A tileable field of surface slopes (∂h/∂x, ∂h/∂z), normalised to an RMS slope magnitude
        /// of 1. It is a sum of waves with whole numbers of cycles per tile, so the texture repeats
        /// without seams. Directions spread around the wind; slope amplitude falls slowly with
        /// wavenumber, as in a wind-sea spectrum. Rows follow z, columns follow x.
        /// </summary>
        public static void GenerateSlopeField(
            int size,
            int componentCount,
            int seed,
            float windDegrees,
            float spreadDegrees,
            float[] slopeX,
            float[] slopeZ)
        {
            if (size < 4 || slopeX == null || slopeZ == null || slopeX.Length < size * size || slopeZ.Length < size * size)
            {
                throw new ArgumentException("El campo de pendientes necesita arreglos de tamaño size².");
            }

            Array.Clear(slopeX, 0, size * size);
            Array.Clear(slopeZ, 0, size * size);
            Random random = new Random(seed);
            double wind = windDegrees * Math.PI / 180d;
            double spread = spreadDegrees * Math.PI / 180d;
            double maxCycles = size / 5d;

            for (int component = 0; component < componentCount; component++)
            {
                // Log-uniform wavenumbers between 3 and size/5 cycles per tile.
                double cycles = 3d * Math.Pow(maxCycles / 3d, random.NextDouble());
                double gaussian = Math.Sqrt(-2d * Math.Log(1d - random.NextDouble())) * Math.Cos(2d * Math.PI * random.NextDouble());
                double direction = wind + gaussian * spread;
                int kx = (int)Math.Round(cycles * Math.Cos(direction));
                int kz = (int)Math.Round(cycles * Math.Sin(direction));
                if (kx == 0 && kz == 0)
                {
                    continue;
                }

                double k = Math.Sqrt(kx * kx + kz * kz);
                double slopeAmplitude = Math.Pow(k, -0.25d) * (0.6d + 0.8d * random.NextDouble());
                double phase = 2d * Math.PI * random.NextDouble();
                double unitX = kx / k;
                double unitZ = kz / k;

                // h = a cos(θ), θ = 2π(kx x + kz z)/size + φ; ∂h/∂(x,z) = −A sin(θ) (kx, kz)/|k|.
                // sin(θ) is advanced along each row by rotating a phasor instead of calling Sin.
                double stepCos = Math.Cos(2d * Math.PI * kx / size);
                double stepSin = Math.Sin(2d * Math.PI * kx / size);
                for (int z = 0; z < size; z++)
                {
                    double rowPhase = 2d * Math.PI * kz * z / size + phase;
                    double c = Math.Cos(rowPhase);
                    double s = Math.Sin(rowPhase);
                    int row = z * size;
                    for (int x = 0; x < size; x++)
                    {
                        float value = (float)(-slopeAmplitude * s);
                        slopeX[row + x] += (float)(value * unitX);
                        slopeZ[row + x] += (float)(value * unitZ);
                        double nextC = c * stepCos - s * stepSin;
                        s = s * stepCos + c * stepSin;
                        c = nextC;
                    }
                }
            }

            double sumSquares = 0d;
            for (int index = 0; index < size * size; index++)
            {
                sumSquares += slopeX[index] * slopeX[index] + slopeZ[index] * slopeZ[index];
            }

            float scale = sumSquares > 0d ? (float)(1d / Math.Sqrt(sumSquares / (size * size))) : 0f;
            for (int index = 0; index < size * size; index++)
            {
                slopeX[index] *= scale;
                slopeZ[index] *= scale;
            }
        }
    }
}
