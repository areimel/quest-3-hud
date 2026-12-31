using System;

namespace Hud.Core
{
    /// <summary>
    /// The strengths the visor effects are drawn with. This is the only place that combines the theme
    /// with the wearer's settings. A new instance is all zero, which draws no effect.
    /// </summary>
    public sealed class EffectDials
    {
        const int MaxMotes = 24;
        const float TextEmissionShare = 0.35f, TextScanShare = 0.25f;
        const float BrightRoomEmission = 0.4f, BrightRoomGlow = 0.6f;

        public float Emission, TextEmission, Glow, GlowReach, Scan, TextScan, ScanPitch, Grain, Fringe,
            Surge, SliceShift, GlassOpacity, GlassVignette, GlassSmudge;
        public HelmetRim Rim;
        public int Motes;

        public static EffectDials Resolve(ThemeTokens theme, AppState state)
        {
            var dials = new EffectDials();
            if (!state.EffectsEnabled) return dials;

            float glow = Factor(state.Glow), texture = Factor(state.DisplayTexture), glass = Factor(state.Glass);

            dials.Emission = theme.Emission * glow;
            dials.Glow = theme.GlowStrength * glow;
            if (state.BrightRoom)
            {
                dials.Emission *= BrightRoomEmission;
                dials.Glow *= BrightRoomGlow;
            }
            dials.TextEmission = TextEmissionShare * dials.Emission;
            dials.GlowReach = theme.GlowReach;

            dials.Scan = theme.ScanlineStrength * texture;
            dials.TextScan = TextScanShare * dials.Scan;
            dials.ScanPitch = theme.ScanlinePitch;
            dials.Grain = theme.Grain * texture;
            dials.Fringe = theme.Fringe * texture;
            dials.SliceShift = theme.SliceShift * texture;
            dials.Surge = theme.PulseStrength;

            dials.GlassOpacity = theme.GlassOpacity * glass;
            dials.GlassVignette = theme.GlassVignette * glass;
            dials.GlassSmudge = theme.GlassSmudge * glass;
            if (state.Glass == EffectLevel.Off) dials.Rim = HelmetRim.None;
            else if (state.Glass == EffectLevel.Low && theme.Rim == HelmetRim.Heavy) dials.Rim = HelmetRim.Light;
            else dials.Rim = theme.Rim;

            dials.Motes = (int)Math.Round(MaxMotes * theme.MoteDensity * Factor(state.Motes), MidpointRounding.AwayFromZero);
            return dials;
        }

        static float Factor(EffectLevel level)
        {
            switch (level)
            {
                case EffectLevel.Off: return 0f;
                case EffectLevel.Low: return 0.5f;
                default: return 1f;
            }
        }
    }

    /// <summary>The shape of the brief surge an event sends through the visor.</summary>
    public static class EffectPulse
    {
        public const float Seconds = 0.6f, MinGapSeconds = 1f;
        const float RiseSeconds = 0.04f;

        /// <summary>0 to 1: a quick rise, then a smooth fall that is over after <see cref="Seconds"/>.</summary>
        public static float Level(float elapsed)
        {
            if (!(elapsed > 0f) || elapsed >= Seconds) return 0f;    // NaN too
            if (elapsed < RiseSeconds) return elapsed / RiseSeconds;
            float fall = (elapsed - RiseSeconds) / (Seconds - RiseSeconds);
            return 1f - fall * fall * (3f - 2f * fall);
        }
    }
}
