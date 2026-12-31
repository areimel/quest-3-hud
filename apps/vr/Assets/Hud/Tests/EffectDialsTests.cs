using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class EffectDialsTests
    {
        const float Tol = 0.0001f;

        static ThemeTokens Theme()
        {
            return new ThemeTokens
            {
                Emission = 0.4f, GlowStrength = 0.6f, GlowReach = 0.9f, ScanlineStrength = 0.2f, ScanlinePitch = 5f,
                Grain = 0.1f, Fringe = 2f, PulseStrength = 0.4f, SliceShift = 8f, GlassOpacity = 0.1f,
                GlassVignette = 0.5f, GlassSmudge = 0.08f, Rim = HelmetRim.Heavy, MoteDensity = 0.7f
            };
        }

        static AppState All(EffectLevel level)
        {
            return new AppState { Glow = level, DisplayTexture = level, Glass = level, Motes = level };
        }

        [Test]
        public void Full_TakesTheThemesValues()
        {
            EffectDials d = EffectDials.Resolve(Theme(), All(EffectLevel.Full));

            Assert.AreEqual(0.4f, d.Emission, Tol);
            Assert.AreEqual(0.14f, d.TextEmission, Tol);
            Assert.AreEqual(0.6f, d.Glow, Tol);
            Assert.AreEqual(0.9f, d.GlowReach, Tol);
            Assert.AreEqual(0.2f, d.Scan, Tol);
            Assert.AreEqual(0.05f, d.TextScan, Tol);
            Assert.AreEqual(5f, d.ScanPitch, Tol);
            Assert.AreEqual(0.1f, d.Grain, Tol);
            Assert.AreEqual(2f, d.Fringe, Tol);
            Assert.AreEqual(0.4f, d.Surge, Tol);
            Assert.AreEqual(8f, d.SliceShift, Tol);
            Assert.AreEqual(0.1f, d.GlassOpacity, Tol);
            Assert.AreEqual(0.5f, d.GlassVignette, Tol);
            Assert.AreEqual(0.08f, d.GlassSmudge, Tol);
            Assert.AreEqual(HelmetRim.Heavy, d.Rim);
            Assert.AreEqual(17, d.Motes);    // 16.8
        }

        [Test]
        public void Low_HalvesAndLightensAHeavyRim()
        {
            EffectDials d = EffectDials.Resolve(Theme(), All(EffectLevel.Low));

            Assert.AreEqual(0.2f, d.Emission, Tol);
            Assert.AreEqual(0.3f, d.Glow, Tol);
            Assert.AreEqual(0.1f, d.Scan, Tol);
            Assert.AreEqual(0.05f, d.Grain, Tol);
            Assert.AreEqual(1f, d.Fringe, Tol);
            Assert.AreEqual(4f, d.SliceShift, Tol);
            Assert.AreEqual(0.4f, d.Surge, Tol);
            Assert.AreEqual(0.05f, d.GlassOpacity, Tol);
            Assert.AreEqual(0.25f, d.GlassVignette, Tol);
            Assert.AreEqual(0.04f, d.GlassSmudge, Tol);
            Assert.AreEqual(HelmetRim.Light, d.Rim);
            Assert.AreEqual(8, d.Motes);    // 8.4
        }

        [Test]
        public void EachSwitchTurnsOffOnlyItsOwnPart()
        {
            AppState state = All(EffectLevel.Full);
            state.Glow = EffectLevel.Off;
            EffectDials d = EffectDials.Resolve(Theme(), state);
            Assert.AreEqual(0f, d.Emission);
            Assert.AreEqual(0f, d.TextEmission);
            Assert.AreEqual(0f, d.Glow);
            Assert.AreEqual(0.2f, d.Scan, Tol);

            state = All(EffectLevel.Full);
            state.DisplayTexture = EffectLevel.Off;
            d = EffectDials.Resolve(Theme(), state);
            Assert.AreEqual(0f, d.Scan);
            Assert.AreEqual(0f, d.TextScan);
            Assert.AreEqual(0f, d.Grain);
            Assert.AreEqual(0f, d.Fringe);
            Assert.AreEqual(0f, d.SliceShift);
            Assert.AreEqual(0.4f, d.Emission, Tol);

            state = All(EffectLevel.Full);
            state.Glass = EffectLevel.Off;
            d = EffectDials.Resolve(Theme(), state);
            Assert.AreEqual(0f, d.GlassOpacity);
            Assert.AreEqual(0f, d.GlassVignette);
            Assert.AreEqual(0f, d.GlassSmudge);
            Assert.AreEqual(HelmetRim.None, d.Rim);
            Assert.AreEqual(17, d.Motes);

            state = All(EffectLevel.Full);
            state.Motes = EffectLevel.Off;
            Assert.AreEqual(0, EffectDials.Resolve(Theme(), state).Motes);
        }

        [Test]
        public void EffectsOff_ZeroesEverything()
        {
            AppState state = All(EffectLevel.Full);
            state.EffectsEnabled = false;

            EffectDials d = EffectDials.Resolve(Theme(), state);

            foreach (float value in new[] { d.Emission, d.TextEmission, d.Glow, d.GlowReach, d.Scan, d.TextScan,
                d.ScanPitch, d.Grain, d.Fringe, d.Surge, d.SliceShift, d.GlassOpacity, d.GlassVignette,
                d.GlassSmudge })
                Assert.AreEqual(0f, value);
            Assert.AreEqual(HelmetRim.None, d.Rim);
            Assert.AreEqual(0, d.Motes);
        }

        [Test]
        public void BrightRoom_DimsEmissionAndGlow()
        {
            AppState state = All(EffectLevel.Full);
            state.BrightRoom = true;

            EffectDials d = EffectDials.Resolve(Theme(), state);

            Assert.AreEqual(0.16f, d.Emission, Tol);
            Assert.AreEqual(0.056f, d.TextEmission, Tol);
            Assert.AreEqual(0.36f, d.Glow, Tol);
            Assert.AreEqual(0.2f, d.Scan, Tol);
        }

        [Test]
        public void Pulse_RisesFastFallsAndEnds()
        {
            Assert.AreEqual(0f, EffectPulse.Level(-1f));
            Assert.AreEqual(0f, EffectPulse.Level(0f));
            Assert.AreEqual(1f, EffectPulse.Level(0.04f), Tol);
            Assert.AreEqual(0f, EffectPulse.Level(EffectPulse.Seconds));
            Assert.AreEqual(0f, EffectPulse.Level(10f));

            float last = EffectPulse.Level(0.04f);
            for (int i = 5; i <= 70; i++)
            {
                float level = EffectPulse.Level(i * 0.01f);
                Assert.GreaterOrEqual(level, 0f);
                Assert.LessOrEqual(level, last + Tol, "falls at " + i);
                last = level;
            }
        }
    }
}
