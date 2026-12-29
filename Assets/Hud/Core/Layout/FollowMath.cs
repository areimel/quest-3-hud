using System;

namespace Hud.Core
{
    public enum FollowMode { Lazy, Locked, RoomPinned }

    /// <summary>Per-profile follow behaviour. Persisted inside a profile.</summary>
    public sealed class FollowSettings
    {
        public FollowMode Mode { get; set; } = FollowMode.Lazy;
        /// <summary>How far the head may turn before a lazy HUD starts to re-centre.</summary>
        public float DeadZoneDegrees { get; set; } = 18f;
        /// <summary>Roughly how long a lazy re-centre takes.</summary>
        public float EaseSeconds { get; set; } = 0.4f;
        /// <summary>Viewing distance in metres.</summary>
        public float Distance { get; set; } = 1f;
        /// <summary>Extra size multiplier on top of distance.</summary>
        public float Scale { get; set; } = 1f;

        public const float MinDistance = 0.6f, MaxDistance = 2.5f, MinScale = 0.6f, MaxScale = 1.6f;

        public void Clamp()
        {
            DeadZoneDegrees = FollowMath.Clamp(DeadZoneDegrees, 0f, 60f);
            EaseSeconds = FollowMath.Clamp(EaseSeconds, 0.05f, 3f);
            Distance = FollowMath.Clamp(Distance, MinDistance, MaxDistance);
            Scale = FollowMath.Clamp(Scale, MinScale, MaxScale);
        }
    }

    /// <summary>Mutable state of a lazy follow: where the HUD currently points.</summary>
    public sealed class FollowState
    {
        public float YawDegrees;
        public bool Recentering;
        public bool Initialised;
    }

    public static class FollowMath
    {
        /// <summary>A re-centre stops once the HUD is this close to the head direction.</summary>
        public const float SettleDegrees = 1f;

        public static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }

        /// <summary>Shortest signed angle from <paramref name="from"/> to <paramref name="to"/>, in (-180, 180].</summary>
        public static float DeltaAngle(float from, float to)
        {
            float d = (to - from) % 360f;
            if (d > 180f) d -= 360f;
            if (d <= -180f) d += 360f;
            return d;
        }

        /// <summary>Fraction of the remaining distance to cover this frame for an exponential ease.</summary>
        public static float EaseFraction(float easeSeconds, float deltaTime)
        {
            if (deltaTime <= 0f) return 0f;
            if (easeSeconds <= 0.0001f) return 1f;
            // About 95% of the way after easeSeconds.
            return 1f - (float)Math.Exp(-3.0 * deltaTime / easeSeconds);
        }

        /// <summary>
        /// Advances a lazy-follow yaw. The HUD holds still while the head stays inside the dead zone,
        /// then eases back to centre and holds again.
        /// </summary>
        public static float StepLazyYaw(FollowState state, float headYaw, FollowSettings settings, float deltaTime)
        {
            if (!state.Initialised)
            {
                state.YawDegrees = headYaw;
                state.Initialised = true;
                state.Recentering = false;
                return state.YawDegrees;
            }

            float delta = DeltaAngle(state.YawDegrees, headYaw);
            if (!state.Recentering && Math.Abs(delta) > settings.DeadZoneDegrees) state.Recentering = true;

            if (state.Recentering)
            {
                state.YawDegrees += delta * EaseFraction(settings.EaseSeconds, deltaTime);
                if (Math.Abs(DeltaAngle(state.YawDegrees, headYaw)) <= SettleDegrees) state.Recentering = false;
            }
            return state.YawDegrees;
        }

        /// <summary>Snaps the follow state onto the head direction (used by recentre and mode changes).</summary>
        public static void Snap(FollowState state, float headYaw)
        {
            state.YawDegrees = headYaw;
            state.Recentering = false;
            state.Initialised = true;
        }
    }
}
