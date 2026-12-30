using System;

namespace Hud.Core
{
    /// <summary>Append only: the order fixes the numeric values.</summary>
    public enum FollowMode { Lazy, Locked, RoomPinned, Sway }

    /// <summary>Per-profile follow behaviour. Persisted inside a profile.</summary>
    public sealed class FollowSettings
    {
        public FollowMode Mode { get; set; } = FollowMode.Sway;
        /// <summary>How much play the visor has in <see cref="FollowMode.Sway"/>; 0 is a rigid lock.</summary>
        public float SwayStrength { get; set; } = 1f;
        /// <summary>How far the head may turn before a lazy HUD starts to re-centre.</summary>
        public float DeadZoneDegrees { get; set; } = 30f;
        /// <summary>How far the head may tilt up or down before a lazy HUD follows it.</summary>
        public float PitchDeadZoneDegrees { get; set; } = 15f;
        /// <summary>Roughly how long a lazy re-centre takes.</summary>
        public float EaseSeconds { get; set; } = 0.4f;
        /// <summary>Viewing distance in metres.</summary>
        public float Distance { get; set; } = 1f;
        /// <summary>Extra size multiplier on top of distance.</summary>
        public float Scale { get; set; } = 1f;

        public const float MinDistance = 0.6f, MaxDistance = 2.5f, MinScale = 0.6f, MaxScale = 1.6f;
        public const float MinSwayStrength = 0f, MaxSwayStrength = 1.5f;
        public const float MinDeadZoneDegrees = 0f, MaxDeadZoneDegrees = 60f;
        public const float MinPitchDeadZoneDegrees = 0f, MaxPitchDeadZoneDegrees = 45f;
        public const float MinEaseSeconds = 0.05f, MaxEaseSeconds = 3f;

        public void Clamp()
        {
            DeadZoneDegrees = FollowMath.Clamp(DeadZoneDegrees, MinDeadZoneDegrees, MaxDeadZoneDegrees);
            PitchDeadZoneDegrees = FollowMath.Clamp(PitchDeadZoneDegrees, MinPitchDeadZoneDegrees, MaxPitchDeadZoneDegrees);
            EaseSeconds = FollowMath.Clamp(EaseSeconds, MinEaseSeconds, MaxEaseSeconds);
            Distance = FollowMath.Clamp(Distance, MinDistance, MaxDistance);
            Scale = FollowMath.Clamp(Scale, MinScale, MaxScale);
            SwayStrength = FollowMath.Clamp(SwayStrength, MinSwayStrength, MaxSwayStrength);
        }
    }

    /// <summary>Mutable state of a lazy follow: where the HUD currently points.</summary>
    public sealed class FollowState
    {
        public float YawDegrees;
        public bool Recentering;
        /// <summary>Positive looks up.</summary>
        public float PitchDegrees;
        public bool PitchRecentering;
        public bool Initialised;
    }

    public static class FollowMath
    {
        /// <summary>A re-centre stops once the HUD is this close to the head direction.</summary>
        public const float SettleDegrees = 1f;
        /// <summary>A lazy HUD tilts with the head only this far, so it never ends up overhead or underfoot.</summary>
        public const float MinPitch = -60f, MaxPitch = 20f;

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
                Snap(state, headYaw, state.PitchDegrees);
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

        /// <summary>
        /// Advances a lazy-follow pitch the same way as yaw: the HUD stays level until the head tilts
        /// past the dead zone (looking down at a bench), then eases to follow, within fixed limits.
        /// </summary>
        public static float StepLazyPitch(FollowState state, float headPitch, FollowSettings settings, float deltaTime)
        {
            if (!state.Initialised) return state.PitchDegrees;
            float target = Clamp(headPitch, MinPitch, MaxPitch);
            float delta = target - state.PitchDegrees;
            if (!state.PitchRecentering && Math.Abs(delta) > settings.PitchDeadZoneDegrees) state.PitchRecentering = true;

            if (state.PitchRecentering)
            {
                state.PitchDegrees += delta * EaseFraction(settings.EaseSeconds, deltaTime);
                if (Math.Abs(target - state.PitchDegrees) <= SettleDegrees) state.PitchRecentering = false;
            }
            return state.PitchDegrees;
        }

        /// <summary>Snaps the follow state onto the head direction (used by recentre and mode changes).</summary>
        public static void Snap(FollowState state, float headYaw, float headPitch = 0f)
        {
            state.YawDegrees = headYaw;
            state.PitchDegrees = Clamp(headPitch, MinPitch, MaxPitch);
            state.Recentering = false;
            state.PitchRecentering = false;
            state.Initialised = true;
        }
    }
}
