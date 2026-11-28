using System;
using UnityEngine;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>
    /// Conversions for the yaw-free J2000 unit vector used across the project
    /// (Unity x = cos δ sin α, y = sin δ, z = cos δ cos α). SkyBackgroundURP.shader repeats
    /// <see cref="EquirectangularUv"/>; keep both in sync.
    /// </summary>
    public static class CelestialSphereMath
    {
        // ICRS → galactic rotation from the Hipparcos documentation (ESA 1997, vol. 1, §1.5.3),
        // the same transform used for NASA SVS Deep Star Maps 2020.
        private static readonly double[,] EquatorialToGalactic =
        {
            { -0.0548755604d, -0.8734370902d, -0.4838350155d },
            { 0.4941094279d, -0.4448296300d, 0.7469822445d },
            { -0.8676661490d, -0.1980763734d, 0.4559837762d }
        };

        public static Vector3 RaDecToDirection(double rightAscensionRadians, double declinationRadians)
        {
            double cosDec = Math.Cos(declinationRadians);
            return new Vector3(
                (float)(cosDec * Math.Sin(rightAscensionRadians)),
                (float)Math.Sin(declinationRadians),
                (float)(cosDec * Math.Cos(rightAscensionRadians))
            );
        }

        public static void DirectionToRaDec(Vector3 direction, out double rightAscensionRadians, out double declinationRadians)
        {
            Vector3 d = direction.normalized;
            rightAscensionRadians = Math.Atan2(d.x, d.z);
            if (rightAscensionRadians < 0d)
            {
                rightAscensionRadians += 2d * Math.PI;
            }

            declinationRadians = Math.Asin(Math.Max(-1d, Math.Min(1d, d.y)));
        }

        /// <summary>
        /// Texture coordinates in a plate carrée sky map centred on 0h with right ascension growing
        /// to the left (the NASA SVS convention). Unity's v = 0 is the bottom row, i.e. δ = −90°.
        /// </summary>
        public static Vector2 EquirectangularUv(Vector3 direction)
        {
            DirectionToRaDec(direction, out double ra, out double dec);
            double u = 0.5d - ra / (2d * Math.PI);
            u -= Math.Floor(u);
            return new Vector2((float)u, (float)(0.5d + dec / Math.PI));
        }

        public static double GalacticLatitudeDegrees(Vector3 direction)
        {
            Vector3 d = direction.normalized;
            // Standard equatorial axes: X towards α = 0, Y towards α = 6h, Z towards the pole.
            double x = d.z;
            double y = d.x;
            double z = d.y;
            double galacticZ = EquatorialToGalactic[2, 0] * x + EquatorialToGalactic[2, 1] * y + EquatorialToGalactic[2, 2] * z;
            return Math.Asin(Math.Max(-1d, Math.Min(1d, galacticZ))) * 180d / Math.PI;
        }

        /// <summary>Angular distance in degrees from a direction to the great-circle arc a→b.</summary>
        public static float AngularDistanceToArcDegrees(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 p = point.normalized;
            a = a.normalized;
            b = b.normalized;
            Vector3 normal = Vector3.Cross(a, b);
            if (normal.sqrMagnitude > 1e-10f)
            {
                normal.Normalize();
                // Project onto the arc's plane; the foot lies on the arc when it is between a and b.
                Vector3 foot = p - Vector3.Dot(p, normal) * normal;
                if (foot.sqrMagnitude > 1e-10f)
                {
                    foot.Normalize();
                    if (Vector3.Dot(Vector3.Cross(a, foot), normal) >= 0f
                        && Vector3.Dot(Vector3.Cross(foot, b), normal) >= 0f)
                    {
                        return Vector3.Angle(p, foot);
                    }
                }
            }

            return Mathf.Min(Vector3.Angle(p, a), Vector3.Angle(p, b));
        }
    }
}
