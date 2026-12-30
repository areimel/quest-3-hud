using System;
using System.Numerics;

namespace Hud.Core
{
    /// <summary>User settings for the curved visor, persisted in <see cref="AppState.Visor"/>.</summary>
    public sealed class VisorSettings
    {
        public const float MinCurveRadius = 0.6f;
        public const float MaxCurveRadius = 1f;
        public const float DefaultCurveRadius = 0.8f;

        /// <summary>Radius of the visor sphere in rig units. 1 is centred on the eye; lower curves more.</summary>
        public float CurveRadius { get; set; } = DefaultCurveRadius;

        public void Clamp()
        {
            // NaN slips through a range clamp and would blank the whole HUD.
            if (float.IsNaN(CurveRadius)) CurveRadius = DefaultCurveRadius;
            CurveRadius = FollowMath.Clamp(CurveRadius, MinCurveRadius, MaxCurveRadius);
        }
    }

    /// <summary>
    /// The one mapping between the flat plane that widgets lay out on and the curved visor they are
    /// drawn on, shared by layout and the ray-caster and mirrored in HudVisor.cginc. Surface space has
    /// its origin at the visor apex, +x right, +y up and +z away from the wearer; the eye sits at
    /// (0, 0, -1). The sphere is centred at (0, 0, -radius).
    /// </summary>
    public static class VisorSurface
    {
        public const float CentreLinePitchDegrees = -10f;
        /// <summary>Canvas units per rig unit.</summary>
        public const float UnitsPerMetre = 1000f;
        /// <summary>Arc length of 1 degree at 1 m, in canvas units.</summary>
        public const float UnitsPerDegree = 17.4533f;

        private const double RadiansToDegrees = 180.0 / Math.PI;

        /// <summary>
        /// Flat (u, v) in canvas units to a surface-space point. Depth is in rig units, negative =
        /// nearer the wearer. u and v are arc lengths on the depth-0 sphere.
        /// </summary>
        public static Vector3 Bend(float u, float v, float depth, float radius)
        {
            double yaw = u / (double)UnitsPerMetre / radius;
            double pitch = v / (double)UnitsPerMetre / radius;
            double r = (double)radius + depth;
            return new Vector3(
                (float)(r * Math.Sin(yaw) * Math.Cos(pitch)),
                (float)(r * Math.Sin(pitch)),
                (float)(r * Math.Cos(yaw) * Math.Cos(pitch) - radius));
        }

        /// <summary>The exact inverse of <see cref="Bend"/>.</summary>
        public static void Unbend(Vector3 surfacePoint, float radius, out float u, out float v, out float depth)
        {
            double x = surfacePoint.X, y = surfacePoint.Y, z = (double)surfacePoint.Z + radius;
            double length = Math.Sqrt(x * x + y * y + z * z);
            double yaw = Math.Atan2(x, z);
            // Rounding can push the ratio just past 1, and the centre itself has no direction.
            double pitch = length > 0.0 ? Math.Asin(Math.Max(-1.0, Math.Min(1.0, y / length))) : 0.0;
            u = (float)(yaw * radius * UnitsPerMetre);
            v = (float)(pitch * radius * UnitsPerMetre);
            depth = (float)(length - radius);
        }

        /// <summary>
        /// First hit of a ray with the glass at the given depth. Only the front half of the sphere
        /// (z beyond its centre) is glass. A ray starting inside the sphere, as from the eye or a hand,
        /// therefore hits at its exit point; one starting outside behind the wearer passes through the
        /// missing rear half and hits the front; one starting beyond the visor and pointing back hits
        /// where it first meets it. Distance is along the normalised direction.
        /// </summary>
        public static bool Raycast(Vector3 origin, Vector3 direction, float depth, float radius,
                                   out float u, out float v, out float distance)
        {
            return Raycast(origin, direction, depth, radius, false, out u, out v, out distance);
        }

        /// <summary>
        /// As above, or with <paramref name="second"/> the hit after the first, if the ray meets the
        /// glass twice. A hand held low and close can be outside the sphere, below the HUD: its ray
        /// enters through bare glass under the sections and reaches the readouts on its way out.
        /// </summary>
        public static bool Raycast(Vector3 origin, Vector3 direction, float depth, float radius, bool second,
                                   out float u, out float v, out float distance)
        {
            u = 0f; v = 0f; distance = 0f;
            double dx = direction.X, dy = direction.Y, dz = direction.Z;
            double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!(length > 0.0)) return false;
            dx /= length; dy /= length; dz /= length;

            double mx = origin.X, my = origin.Y, mz = (double)origin.Z + radius;
            double r = (double)radius + depth;
            double b = mx * dx + my * dy + mz * dz;
            double discriminant = b * b - (mx * mx + my * my + mz * mz - r * r);
            if (r <= 0.0 || !(discriminant >= 0.0)) return false;

            double root = Math.Sqrt(discriminant);
            double near = -b - root, far = -b + root;
            bool nearHits = near > 0.0 && mz + near * dz > 0.0;
            bool farHits = far > 0.0 && mz + far * dz > 0.0;
            if (second ? !(nearHits && farHits) : !(nearHits || farHits)) return false;
            double t = nearHits && !second ? near : far;

            var hit = new Vector3((float)(origin.X + t * dx), (float)(origin.Y + t * dy), (float)(origin.Z + t * dz));
            float hitDepth;
            Unbend(hit, radius, out u, out v, out hitDepth);
            distance = (float)t;
            return true;
        }

        /// <summary>
        /// Where a flat point appears from the eye, for comfort checks: yaw from the centre line and
        /// pitch from the rig's forward (horizon) axis. The centre-line tilt is added to the pitch
        /// angle, which is a close approximation away from the centre line, not a full rotation.
        /// </summary>
        public static void EyeAngles(float u, float v, float radius, out float yawDegrees, out float pitchDegrees)
        {
            Vector3 p = Bend(u, v, 0f, radius);
            double x = p.X, y = p.Y, z = p.Z + 1.0;
            yawDegrees = (float)(Math.Atan2(x, z) * RadiansToDegrees);
            pitchDegrees = (float)(Math.Atan2(y, Math.Sqrt(x * x + z * z)) * RadiansToDegrees) + CentreLinePitchDegrees;
        }
    }
}
