using System;
using System.Numerics;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class SwayMathTests
    {
        private const float Frame = 1f / 72f;
        private const float Eps = 0.001f;

        private float yaw, pitch;
        private SwayState state;

        [SetUp]
        public void SetUp()
        {
            state = new SwayState();
            yaw = 0f;
            pitch = 0f;
        }

        private void Step(float deltaYaw, float deltaPitch, float strength = 1f, float dt = Frame)
        {
            SwayMath.Step(state, deltaYaw, deltaPitch, strength, dt, out yaw, out pitch);
        }

        /// <summary>Turns at a steady rate in degrees per second; 0 holds the head still.</summary>
        private void Turn(float yawRate, float pitchRate, float seconds, float strength = 1f)
        {
            int frames = (int)Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++) Step(yawRate * Frame, pitchRate * Frame, strength);
        }

        [Test]
        public void ZeroInput_StaysExactlyZero()
        {
            for (int i = 0; i < 720; i++)
            {
                Step(0f, 0f);
                Assert.AreEqual(0f, yaw);
                Assert.AreEqual(0f, pitch);
            }
        }

        [Test]
        public void SmallTurn_LeavesTheVisorWhereItWasInTheWorld()
        {
            float turned = 0f;
            for (int i = 0; i < 9; i++)
            {
                Step(1f / 9f, 0f);
                turned += 1f / 9f;
                Assert.AreEqual(-turned, yaw, 0.15f);
            }
        }

        [TestCase(10f, 0.1f)]
        [TestCase(30f, 1f)]
        [TestCase(200f, 1f)]
        [TestCase(-200f, 0.3f)]
        public void AfterTheHeadStops_SettlesToCentreWithoutOvershoot(float rate, float seconds)
        {
            Turn(rate, rate, seconds);

            for (int i = 0; i < 108; i++)
            {
                Step(0f, 0f);
                Assert.That(yaw * Math.Sign(rate), Is.LessThanOrEqualTo(0f));
                Assert.That(pitch * Math.Sign(rate), Is.LessThanOrEqualTo(0f));
            }

            Assert.AreEqual(0f, yaw, 0.05f);
            Assert.AreEqual(0f, pitch, 0.05f);
        }

        [Test]
        public void FastTurn_TrailsBehind_ButNeverPastTheMaximumLag()
        {
            for (int i = 0; i < 72; i++)
            {
                Step(200f * Frame, 200f * Frame);
                Assert.Less(yaw, 0f);
                Assert.Less(pitch, 0f);
                Assert.Less(Math.Abs(yaw), SwayMath.YawMaxLagDegrees);
                Assert.Less(Math.Abs(pitch), SwayMath.PitchMaxLagDegrees);
            }
            Assert.Greater(Math.Abs(yaw), 0.9f * SwayMath.YawMaxLagDegrees);
        }

        [TestCase(10f)]
        [TestCase(30f)]
        [TestCase(60f)]
        [TestCase(200f)]
        public void FrameRate_DoesNotChangeTheMotion(float rate)
        {
            float[] reference = Trace(72, rate);
            foreach (int hz in new[] { 90, 120 })
            {
                float[] other = Trace(hz, rate);
                for (int i = 0; i < reference.Length; i++) Assert.AreEqual(reference[i], other[i], 0.15f, hz + " Hz, sample " + i);
            }
        }

        /// <summary>Half a second of turning then stillness, sampled six times a second.</summary>
        private static float[] Trace(int hz, float rate)
        {
            var sway = new SwayState();
            var samples = new float[12];
            for (int sample = 0; sample < samples.Length; sample++)
            {
                for (int i = 0; i < hz / 6; i++)
                {
                    float y, p;
                    SwayMath.Step(sway, sample < 3 ? rate / hz : 0f, 0f, 1f, 1f / hz, out y, out p);
                    samples[sample] = y;
                }
            }
            return samples;
        }

        [Test]
        public void StrengthZero_IsRigid_AndForgetsEarlierMotion()
        {
            Turn(100f, 100f, 0.5f);

            Step(3f, 3f, 0f);
            Assert.AreEqual(0f, yaw);
            Assert.AreEqual(0f, pitch);

            Step(0f, 0f);
            Assert.AreEqual(0f, yaw);
            Assert.AreEqual(0f, pitch);
        }

        [TestCase(0.5f)]
        [TestCase(1.5f)]
        public void Strength_ScalesTheLimits(float strength)
        {
            Turn(200f, 200f, 1f);
            float fullYaw = yaw, fullPitch = pitch;
            state.Reset();

            Turn(200f, 200f, 1f, strength);

            Assert.AreEqual(fullYaw * strength, yaw, 0.01f);
            Assert.AreEqual(fullPitch * strength, pitch, 0.01f);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void NoTimePassed_RepeatsTheLastOutput(float dt)
        {
            Turn(100f, 50f, 0.3f);
            float beforeYaw = yaw, beforePitch = pitch;

            Step(5f, 5f, 1f, dt);

            Assert.AreEqual(beforeYaw, yaw);
            Assert.AreEqual(beforePitch, pitch);
        }

        [Test]
        public void LongPause_Resets()
        {
            Turn(100f, 100f, 0.5f);

            Step(1f, 1f, 1f, 5f);
            Assert.AreEqual(0f, yaw);
            Assert.AreEqual(0f, pitch);

            Step(0f, 0f);
            Assert.AreEqual(0f, yaw);
        }

        [Test]
        public void FrameHitch_IsIntegratedAsTheLongestStep()
        {
            Step(2f, 0f, 1f, 0.2f);
            float hitch = yaw;
            state.Reset();

            Step(2f, 0f, 1f, SwayMath.MaxStepSeconds);

            Assert.AreEqual(yaw, hitch);
        }

        [TestCase(180f, 0f)]
        [TestCase(0f, -180f)]
        [TestCase(float.NaN, 0f)]
        public void TrackingJump_Resets(float deltaYaw, float deltaPitch)
        {
            Turn(100f, 100f, 0.5f);

            Step(deltaYaw, deltaPitch);

            Assert.AreEqual(0f, yaw);
            Assert.AreEqual(0f, pitch);
        }

        [Test]
        public void YawAndPitch_AreIndependent()
        {
            Turn(100f, 0f, 0.5f);
            Assert.AreNotEqual(0f, yaw);
            Assert.AreEqual(0f, pitch);

            state.Reset();
            Turn(0f, 100f, 0.5f);
            Assert.AreEqual(0f, yaw);
            Assert.AreNotEqual(0f, pitch);
        }

        private static float Radians(float degrees) { return degrees * (float)(Math.PI / 180.0); }

        private static Quaternion TurnRight(float degrees) { return Quaternion.CreateFromAxisAngle(Vector3.UnitY, Radians(degrees)); }

        private static Quaternion LookUp(float degrees) { return Quaternion.CreateFromAxisAngle(Vector3.UnitX, Radians(-degrees)); }

        [TestCase(0f, 0f)]
        [TestCase(0f, -80f)]
        [TestCase(130f, -80f)]
        [TestCase(250f, 45f)]
        public void HeadLocalDelta_MeasuresAboutTheHeadsOwnAxes(float startYaw, float startPitch)
        {
            Quaternion previous = TurnRight(startYaw) * LookUp(startPitch);
            float y, p;

            SwayMath.HeadLocalDelta(previous, previous * TurnRight(10f), out y, out p);
            Assert.AreEqual(10f, y, Eps);
            Assert.AreEqual(0f, p, Eps);

            SwayMath.HeadLocalDelta(previous, previous * LookUp(10f), out y, out p);
            Assert.AreEqual(0f, y, Eps);
            Assert.AreEqual(10f, p, Eps);
        }

        [Test]
        public void HeadLocalDelta_IgnoresTheSignOfTheQuaternion()
        {
            float y, p;
            SwayMath.HeadLocalDelta(Quaternion.Identity, Quaternion.Negate(TurnRight(10f)), out y, out p);

            Assert.AreEqual(10f, y, Eps);
            Assert.AreEqual(0f, p, Eps);
        }

        [TestCase(0f, 0f)]
        [TestCase(4f, 0f)]
        [TestCase(0f, 3f)]
        [TestCase(-3.5f, 2f)]
        public void Offset_UsesTheSameSignsAsHeadLocalDelta(float offsetYaw, float offsetPitch)
        {
            float y, p;
            SwayMath.HeadLocalDelta(Quaternion.Identity, Quaternion.Identity * SwayMath.Offset(offsetYaw, offsetPitch),
                out y, out p);

            Assert.AreEqual(offsetYaw, y, Eps);
            Assert.AreEqual(offsetPitch, p, Eps);
        }
    }
}
