using System;
using System.Numerics;

namespace Hud.Core
{
    /// <summary>
    /// Memory of the "locked with sway" follow between frames. All angles are degrees, and offsets are
    /// the visor relative to the head, so zero means dead centre.
    /// </summary>
    public sealed class SwayState
    {
        internal struct Axis
        {
            /// <summary>Where the visor is being drawn back to: the play left in the helmet.</summary>
            public float Anchor;
            /// <summary>The visor offset before the soft limit.</summary>
            public float Offset;
            /// <summary>Velocity of the offset relative to the anchor, degrees per second.</summary>
            public float Velocity;
            /// <summary>Last value handed out, repeated when no time has passed.</summary>
            public float Output;
        }

        internal Axis Yaw, Pitch;

        /// <summary>Stops the spring where it is, so a held visor does not lurch when it is let go.</summary>
        public void Settle()
        {
            Yaw.Velocity = 0f;
            Pitch.Velocity = 0f;
        }

        public void Reset()
        {
            Yaw = new Axis();
            Pitch = new Axis();
        }
    }

    /// <summary>
    /// The HUD as a helmet visor with a little play: small head movements leave it where it is in the
    /// world, larger ones drag it along slightly late, and it settles back to centre when the head stops.
    /// </summary>
    public static class SwayMath
    {
        // At strength 1. Pitch is tighter than yaw because vertical lag is felt sooner.
        public const float YawPlayDegrees = 1.5f, YawMaxLagDegrees = 4f;
        public const float PitchPlayDegrees = 1f, PitchMaxLagDegrees = 3f;
        /// <summary>Spring rate in radians per second: stiff enough to settle well within a second.</summary>
        public const float SpringRate = 18f;
        /// <summary>Time constant with which the play zone drifts back to centre, so no offset lingers.</summary>
        public const float RecentreSeconds = 0.35f;
        /// <summary>The unlimited offset is held within this many maximum lags, so it unwinds quickly.</summary>
        public const float WindupLimit = 2f;
        /// <summary>A longer gap is a pause or headset sleep; old motion means nothing after it.</summary>
        public const float ResetAfterSeconds = 0.25f;
        /// <summary>The longest step integrated, so a frame hitch does not lurch the visor.</summary>
        public const float MaxStepSeconds = 0.1f;
        /// <summary>A bigger turn in one frame is a tracking jump or recentre, not a head movement.</summary>
        public const float JumpDegrees = 45f;

        const double DegreesPerRadian = 180.0 / Math.PI;

        /// <summary>
        /// Advances the sway by one frame. <paramref name="deltaYaw"/> and <paramref name="deltaPitch"/>
        /// are how far the head turned since the last call (see <see cref="HeadLocalDelta"/>). The outputs
        /// are the visor's offset from the head. A strength of 0 or less is a rigid lock.
        /// </summary>
        public static void Step(SwayState state, float deltaYaw, float deltaPitch, float strength,
            float deltaTime, out float offsetYaw, out float offsetPitch)
        {
            // The negated comparisons also catch NaN, which would otherwise stick in the state for good.
            if (!(strength > 0f))
            {
                state.Reset();
            }
            else if (deltaTime > 0f)
            {
                bool usable = deltaTime <= ResetAfterSeconds
                    && Math.Abs(deltaYaw) <= JumpDegrees && Math.Abs(deltaPitch) <= JumpDegrees;
                if (usable)
                {
                    float dt = Math.Min(deltaTime, MaxStepSeconds);
                    StepAxis(ref state.Yaw, deltaYaw, YawPlayDegrees * strength, YawMaxLagDegrees * strength, dt);
                    StepAxis(ref state.Pitch, deltaPitch, PitchPlayDegrees * strength, PitchMaxLagDegrees * strength, dt);
                }
                else
                {
                    state.Reset();
                }
            }
            offsetYaw = state.Yaw.Output;
            offsetPitch = state.Pitch.Output;
        }

        static void StepAxis(ref SwayState.Axis axis, float delta, float play, float maxLag, float dt)
        {
            // Turning the head moves the anchor and the visor the other way: both stay put in the world.
            // The anchor only goes as far as the play allows, then slowly returns to centre.
            axis.Anchor = FollowMath.Clamp(axis.Anchor - delta, -play, play) * (float)Math.Exp(-dt / RecentreSeconds);
            axis.Offset -= delta;

            // Exact step of a critically damped spring, so it behaves the same at any frame rate.
            float y = axis.Offset - axis.Anchor;
            float j = axis.Velocity + SpringRate * y;
            float e = (float)Math.Exp(-SpringRate * dt);
            float next = (y + j * dt) * e;
            axis.Velocity = (axis.Velocity - SpringRate * j * dt) * e;

            float limit = WindupLimit * maxLag;
            axis.Offset = FollowMath.Clamp(axis.Anchor + next, -limit, limit);
            // Soft maximum: close to linear for small lags, never reaching maxLag for large ones.
            axis.Output = maxLag * (float)Math.Tanh(axis.Offset / maxLag);
        }

        /// <summary>
        /// How far the head turned between two poses, measured about its own axes, in degrees.
        /// <paramref name="deltaYaw"/> is about local up, positive turning right;
        /// <paramref name="deltaPitch"/> is about local right, positive looking up.
        /// <para>
        /// Assumes Unity's convention (left-handed: x right, y up, z forward), with the components of a
        /// UnityEngine.Quaternion copied straight across. A positive rotation about +y turns right; a
        /// positive rotation about +x looks down, so pitch-up is the negated x component.
        /// </para>
        /// Uses the rotation vector rather than Euler angles, which break down when looking straight down.
        /// </summary>
        public static void HeadLocalDelta(Quaternion previous, Quaternion current,
            out float deltaYaw, out float deltaPitch)
        {
            Quaternion relative = Quaternion.Normalize(Quaternion.Conjugate(previous) * current);
            // q and -q are the same rotation; take the one that goes the short way round.
            if (relative.W < 0f) relative = Quaternion.Negate(relative);

            double sine = Math.Sqrt(relative.X * relative.X + relative.Y * relative.Y + relative.Z * relative.Z);
            // Angle divided by sin(angle / 2) tends to 2 as the angle goes to nothing.
            double scale = sine > 1e-7 ? 2.0 * Math.Atan2(sine, relative.W) / sine : 2.0;

            deltaYaw = (float)(relative.Y * scale * DegreesPerRadian);
            deltaPitch = (float)(-relative.X * scale * DegreesPerRadian);
        }

        /// <summary>
        /// The local rotation that places the visor (visor = head * offset) for offsets returned by
        /// <see cref="Step"/>, in the same convention as <see cref="HeadLocalDelta"/>. It never rolls.
        /// </summary>
        public static Quaternion Offset(float offsetYaw, float offsetPitch)
        {
            double x = -offsetPitch / DegreesPerRadian;
            double y = offsetYaw / DegreesPerRadian;
            double angle = Math.Sqrt(x * x + y * y);
            if (angle < 1e-9) return Quaternion.Identity;

            double scale = Math.Sin(angle / 2.0) / angle;
            return new Quaternion((float)(x * scale), (float)(y * scale), 0f, (float)Math.Cos(angle / 2.0));
        }
    }
}
