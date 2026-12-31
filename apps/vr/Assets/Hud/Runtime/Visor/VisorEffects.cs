using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The only writer of the shader globals behind the visor effects (HudVisorFx.cginc): their
    /// strengths, the grain's seed and the pulse an event sends through the visor.
    /// </summary>
    public static class VisorEffects
    {
        const string FringeKeyword = "HUD_FX_FRINGE";
        const float GrainHz = 8f, GrainCells = 667f, SliceBands = 70f, FringeStart = 0.25f;
        /// <summary>Seeds are whole numbers from 0 to 200, so the shader's hash stays precise.</summary>
        const int SeedRange = 201, SeedStepX = 37, SeedStepY = 91, SliceSeedStep = 53;

        static readonly int LightId = Shader.PropertyToID("_HudFxLight");
        static readonly int ScanId = Shader.PropertyToID("_HudFxScan");
        static readonly int GrainId = Shader.PropertyToID("_HudFxGrain");
        static readonly int FringeId = Shader.PropertyToID("_HudFxFringe");
        static readonly int PulseId = Shader.PropertyToID("_HudFxPulse");

        /// <summary>The strengths in force. All zero until the first <see cref="Apply"/>.</summary>
        public static EffectDials Current = new EffectDials();

        /// <summary>Raised with its strength when a pulse starts.</summary>
        public static event Action<float> Kicked;

        static float time, kickTime = float.NegativeInfinity, strength, level;
        static int grainFrame, sliceSeed;
        static bool starting;

        public static void Apply(EffectDials d)
        {
            Current = d ?? new EffectDials();
            if (Current.Surge <= 0f)
            {
                level = 0f;
                starting = false;
                strength = 0f;
            }

            Shader.SetGlobalVector(LightId, new Vector4(Current.Emission, Current.TextEmission, Current.Surge, 0f));
            float lines = Current.ScanPitch > 0f ? 1000f / Current.ScanPitch : 0f;
            Shader.SetGlobalVector(ScanId, new Vector4(Current.Scan, Current.TextScan, lines, Current.Grain));
            Shader.SetGlobalVector(FringeId, new Vector4(Current.Fringe, FringeStart, 1f / (1f - FringeStart), 0f));
            SetGrain();
            SetPulse();

            if (Current.Fringe > 0f) Shader.EnableKeyword(FringeKeyword);
            else Shader.DisableKeyword(FringeKeyword);
        }

        /// <summary>
        /// Starts a pulse on the next <see cref="Tick"/>. Ignored when the theme or the wearer has no
        /// surge, or within <see cref="EffectPulse.MinGapSeconds"/> of the last one.
        /// </summary>
        public static void Kick(float strength)
        {
            if (Current.Surge <= 0f || strength <= 0f) return;
            if (starting || time - kickTime < EffectPulse.MinGapSeconds) return;
            starting = true;
            VisorEffects.strength = strength;
            sliceSeed = (sliceSeed + SliceSeedStep) % SeedRange;
            SetPulse();
            Kicked?.Invoke(strength);
        }

        /// <summary>
        /// <paramref name="now"/> is wall-clock seconds counted from a recent origin, such as the
        /// app's start: seconds since 1970 do not fit a float.
        /// </summary>
        public static void Tick(float now)
        {
            // A clock that went back would otherwise hold off every later pulse.
            if (now < kickTime) kickTime = float.NegativeInfinity;
            time = now;

            int frame = (int)((long)Math.Floor(now * GrainHz) % SeedRange);
            if (frame != grainFrame)
            {
                grainFrame = frame;
                SetGrain();
            }

            if (starting)
            {
                starting = false;
                kickTime = now;
            }
            float next = strength * EffectPulse.Level(now - kickTime);
            if (next == level) return;
            level = next;
            SetPulse();
        }

        static void SetGrain()
        {
            Shader.SetGlobalVector(GrainId, new Vector4(grainFrame * SeedStepX % SeedRange,
                grainFrame * SeedStepY % SeedRange, GrainCells, 0f));
        }

        static void SetPulse()
        {
            Shader.SetGlobalVector(PulseId, new Vector4(level, Current.SliceShift / 1000f, SliceBands, sliceSeed));
        }
    }
}
