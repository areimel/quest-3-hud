using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class FollowMathTests
    {
        private const float Frame = 1f / 72f;
        private const float Eps = 0.001f;

        private static FollowState StartAt(float yaw, FollowSettings settings)
        {
            var state = new FollowState();
            FollowMath.StepLazyYaw(state, yaw, settings, Frame);
            return state;
        }

        private static void Run(FollowState state, float headYaw, FollowSettings settings, int frames)
        {
            for (int i = 0; i < frames; i++) FollowMath.StepLazyYaw(state, headYaw, settings, Frame);
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(10f, 30f, 20f)]
        [TestCase(30f, 10f, -20f)]
        [TestCase(359f, 1f, 2f)]
        [TestCase(1f, 359f, -2f)]
        [TestCase(0f, 180f, 180f)]
        [TestCase(180f, 0f, 180f)]
        [TestCase(0f, 181f, -179f)]
        [TestCase(0f, 720f, 0f)]
        [TestCase(-170f, 170f, -20f)]
        public void DeltaAngle_TakesTheShortWayRound(float from, float to, float expected)
        {
            Assert.AreEqual(expected, FollowMath.DeltaAngle(from, to), Eps);
        }

        [Test]
        public void EaseFraction_Bounds()
        {
            Assert.AreEqual(0f, FollowMath.EaseFraction(0.4f, 0f));
            Assert.AreEqual(0f, FollowMath.EaseFraction(0.4f, -1f));
            Assert.AreEqual(1f, FollowMath.EaseFraction(0f, Frame));
            Assert.AreEqual(1f - (float)Math.Exp(-3.0), FollowMath.EaseFraction(0.4f, 0.4f), Eps);
            Assert.That(FollowMath.EaseFraction(0.4f, 100f), Is.InRange(0.999f, 1f));
        }

        [Test]
        public void EaseFraction_GrowsWithFrameTime_AndShrinksWithEaseTime()
        {
            float previous = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float f = FollowMath.EaseFraction(0.4f, i * Frame);
                Assert.Greater(f, previous);
                Assert.Less(f, 1f);
                previous = f;
            }
            Assert.Greater(FollowMath.EaseFraction(0.2f, Frame), FollowMath.EaseFraction(0.8f, Frame));
        }

        [Test]
        public void FirstStep_SnapsToTheHead()
        {
            var state = new FollowState();

            float yaw = FollowMath.StepLazyYaw(state, 137f, new FollowSettings(), Frame);

            Assert.AreEqual(137f, yaw);
            Assert.AreEqual(137f, state.YawDegrees);
            Assert.IsTrue(state.Initialised);
            Assert.IsFalse(state.Recentering);
        }

        [TestCase(10f)]
        [TestCase(-17.9f)]
        [TestCase(18f)]
        public void InsideTheDeadZone_HoldsStill(float headYaw)
        {
            var settings = new FollowSettings { DeadZoneDegrees = 18f };
            var state = StartAt(0f, settings);

            Run(state, headYaw, settings, 144);

            Assert.AreEqual(0f, state.YawDegrees);
            Assert.IsFalse(state.Recentering);
        }

        [TestCase(19f)]
        [TestCase(-19f)]
        public void BeyondTheDeadZone_StartsRecentring(float headYaw)
        {
            var settings = new FollowSettings { DeadZoneDegrees = 18f };
            var state = StartAt(0f, settings);

            float yaw = FollowMath.StepLazyYaw(state, headYaw, settings, Frame);

            Assert.IsTrue(state.Recentering);
            Assert.AreEqual(headYaw * FollowMath.EaseFraction(settings.EaseSeconds, Frame), yaw, Eps);
        }

        [Test]
        public void Recentring_ConvergesThenStops_AndIgnoresASmallTurn()
        {
            var settings = new FollowSettings { DeadZoneDegrees = 18f };
            var state = StartAt(0f, settings);

            Run(state, 40f, settings, 144);

            Assert.IsFalse(state.Recentering);
            Assert.That(Math.Abs(FollowMath.DeltaAngle(state.YawDegrees, 40f)), Is.LessThanOrEqualTo(FollowMath.SettleDegrees));

            float settled = state.YawDegrees;
            Run(state, 50f, settings, 144);
            Assert.AreEqual(settled, state.YawDegrees);
            Assert.IsFalse(state.Recentering);
        }

        [Test]
        public void Recentring_KeepsGoingInsideTheDeadZone_UntilSettled()
        {
            var settings = new FollowSettings { DeadZoneDegrees = 18f };
            var state = StartAt(0f, settings);
            Run(state, 30f, settings, 10);
            Assert.That(FollowMath.DeltaAngle(state.YawDegrees, 30f), Is.InRange(FollowMath.SettleDegrees, 18f));

            Assert.IsTrue(state.Recentering);
        }

        [TestCase(350f, 20f)]
        [TestCase(10f, 340f)]
        public void Recentring_TakesTheShortWayAcrossTheWrap(float start, float target)
        {
            var settings = new FollowSettings { DeadZoneDegrees = 18f };
            var state = StartAt(start, settings);
            float total = Math.Abs(FollowMath.DeltaAngle(start, target));

            for (int i = 0; i < 144; i++)
            {
                FollowMath.StepLazyYaw(state, target, settings, Frame);
                Assert.That(Math.Abs(FollowMath.DeltaAngle(state.YawDegrees, target)), Is.LessThanOrEqualTo(total));
            }

            Assert.IsFalse(state.Recentering);
            Assert.That(Math.Abs(FollowMath.DeltaAngle(state.YawDegrees, target)), Is.LessThanOrEqualTo(FollowMath.SettleDegrees));
        }

        [Test]
        public void Snap_JumpsAndCancelsRecentring()
        {
            var state = new FollowState { YawDegrees = 5f, Recentering = true };

            FollowMath.Snap(state, 200f);

            Assert.AreEqual(200f, state.YawDegrees);
            Assert.IsFalse(state.Recentering);
            Assert.IsTrue(state.Initialised);
        }

        [Test]
        public void Settings_DefaultToSway_WithoutRenumberingSavedModes()
        {
            var settings = new FollowSettings();
            Assert.AreEqual(FollowMode.Sway, settings.Mode);
            Assert.AreEqual(1f, settings.SwayStrength);
            Assert.AreEqual(0, (int)FollowMode.Lazy);
            Assert.AreEqual(1, (int)FollowMode.Locked);
            Assert.AreEqual(2, (int)FollowMode.RoomPinned);
            Assert.AreEqual(3, (int)FollowMode.Sway);
        }

        [Test]
        public void Settings_Clamp_LimitsBothEnds()
        {
            var low = new FollowSettings { DeadZoneDegrees = -5f, EaseSeconds = 0f, Distance = 0f, Scale = 0f, SwayStrength = -1f };
            low.Clamp();
            Assert.AreEqual(0f, low.DeadZoneDegrees);
            Assert.AreEqual(0.05f, low.EaseSeconds);
            Assert.AreEqual(FollowSettings.MinDistance, low.Distance);
            Assert.AreEqual(FollowSettings.MinScale, low.Scale);
            Assert.AreEqual(0f, low.SwayStrength);

            var high = new FollowSettings { DeadZoneDegrees = 500f, EaseSeconds = 50f, Distance = 50f, Scale = 50f, SwayStrength = 50f };
            high.Clamp();
            Assert.AreEqual(60f, high.DeadZoneDegrees);
            Assert.AreEqual(3f, high.EaseSeconds);
            Assert.AreEqual(FollowSettings.MaxDistance, high.Distance);
            Assert.AreEqual(FollowSettings.MaxScale, high.Scale);
            Assert.AreEqual(FollowSettings.MaxSwayStrength, high.SwayStrength);
        }

        [Test]
        public void LazyPitch_HoldsInsideDeadZone_ThenFollowsAndSettles()
        {
            var settings = new FollowSettings { PitchDeadZoneDegrees = 15f, EaseSeconds = 0.4f };
            var state = new FollowState();
            FollowMath.Snap(state, 0f, 0f);

            for (int i = 0; i < 72; i++) FollowMath.StepLazyPitch(state, -10f, settings, 1f / 72f);
            Assert.AreEqual(0f, state.PitchDegrees, 0.001f, "A small nod must not move the HUD.");

            for (int i = 0; i < 144; i++) FollowMath.StepLazyPitch(state, -45f, settings, 1f / 72f);
            Assert.AreEqual(-45f, state.PitchDegrees, FollowMath.SettleDegrees + 0.01f);
            Assert.IsFalse(state.PitchRecentering);
        }

        [Test]
        public void LazyPitch_IsClampedSoTheHudNeverGoesOverheadOrUnderfoot()
        {
            var settings = new FollowSettings();
            var state = new FollowState();
            FollowMath.Snap(state, 0f, 0f);
            for (int i = 0; i < 300; i++) FollowMath.StepLazyPitch(state, -89f, settings, 1f / 72f);
            Assert.GreaterOrEqual(state.PitchDegrees, FollowMath.MinPitch - 0.01f);
            for (int i = 0; i < 300; i++) FollowMath.StepLazyPitch(state, 80f, settings, 1f / 72f);
            Assert.LessOrEqual(state.PitchDegrees, FollowMath.MaxPitch + 0.01f);
        }

        [Test]
        public void Snap_ClampsPitch()
        {
            var state = new FollowState();
            FollowMath.Snap(state, 90f, -85f);
            Assert.AreEqual(FollowMath.MinPitch, state.PitchDegrees, 0.001f);
            Assert.AreEqual(90f, state.YawDegrees, 0.001f);
        }
    }
}
