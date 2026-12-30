using System.Numerics;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class VisorSurfaceTests
    {
        private static readonly Vector3 Eye = new Vector3(0f, 0f, -1f);
        private static readonly float[] Radii = { 0.6f, 0.8f, 1f };
        /// <summary>Flat points spanning the range the sections cover.</summary>
        private static readonly float[][] Points =
        {
            new[] { 0f, 0f }, new[] { -450f, 340f }, new[] { 450f, 340f },
            new[] { -450f, -350f }, new[] { 450f, -350f }, new[] { 120f, -60f },
        };

        [Test]
        public void Bend_Zero_IsTheApex()
        {
            foreach (float radius in Radii)
            {
                Vector3 p = VisorSurface.Bend(0f, 0f, 0f, radius);
                Assert.AreEqual(0f, p.Length(), 1e-6f);
            }
        }

        [Test]
        public void Bend_NegativeDepth_IsNearerTheWearer()
        {
            Assert.AreEqual(-0.1f, VisorSurface.Bend(0f, 0f, -0.1f, 0.8f).Z, 1e-6f);
        }

        [TestCase(0.6f, 0f)]
        [TestCase(0.6f, -0.1f)]
        [TestCase(0.8f, 0f)]
        [TestCase(0.8f, -0.1f)]
        [TestCase(1f, 0f)]
        [TestCase(1f, -0.1f)]
        public void Unbend_InvertsBend(float radius, float depth)
        {
            foreach (var point in Points)
            {
                float u, v, d;
                VisorSurface.Unbend(VisorSurface.Bend(point[0], point[1], depth, radius), radius, out u, out v, out d);
                Assert.AreEqual(point[0], u, 0.01f);
                Assert.AreEqual(point[1], v, 0.01f);
                Assert.AreEqual(depth, d, 1e-5f);
            }
        }

        [Test]
        public void EyeAngles_WhenCentredOnTheEye_MatchTheFlatAngles()
        {
            foreach (var point in Points)
            {
                float yaw, pitch;
                VisorSurface.EyeAngles(point[0], point[1], 1f, out yaw, out pitch);
                Assert.AreEqual(point[0] / VisorSurface.UnitsPerDegree, yaw, 0.01f);
                Assert.AreEqual(point[1] / VisorSurface.UnitsPerDegree + VisorSurface.CentreLinePitchDegrees, pitch, 0.01f);
            }
        }

        [TestCase(0.6f, 0f)]
        [TestCase(0.8f, 0f)]
        [TestCase(0.8f, -0.1f)]
        [TestCase(1f, -0.1f)]
        public void Raycast_FromTheEye_FindsTheAimedPoint(float radius, float depth)
        {
            foreach (var point in Points)
            {
                Vector3 toTarget = VisorSurface.Bend(point[0], point[1], depth, radius) - Eye;
                float u, v, distance;
                // Three times the length checks that the direction is normalised.
                Assert.IsTrue(VisorSurface.Raycast(Eye, toTarget * 3f, depth, radius, out u, out v, out distance));
                Assert.AreEqual(point[0], u, 0.05f);
                Assert.AreEqual(point[1], v, 0.05f);
                Assert.AreEqual(toTarget.Length(), distance, 1e-4f);
            }
        }

        [Test]
        public void Raycast_PointingAway_Misses()
        {
            foreach (float radius in Radii)
            {
                float u, v, distance;
                Assert.IsFalse(VisorSurface.Raycast(Eye, new Vector3(0f, 0f, -1f), 0f, radius, out u, out v, out distance));
            }
        }

        [Test]
        public void Raycast_FromBeyondTheVisor_HitsTheNearSideOfTheGlass()
        {
            float u, v, distance;
            Assert.IsTrue(VisorSurface.Raycast(new Vector3(0f, 0f, 0.5f), new Vector3(0f, 0f, -1f), 0f, 0.8f,
                                               out u, out v, out distance));
            Assert.AreEqual(0f, u, 0.01f);
            Assert.AreEqual(0.5f, distance, 1e-5f);
        }

        [Test]
        public void Raycast_ZeroDirection_Misses()
        {
            float u, v, distance;
            Assert.IsFalse(VisorSurface.Raycast(Eye, Vector3.Zero, 0f, 0.8f, out u, out v, out distance));
        }

        [TestCase(0.1f, 0.6f)]
        [TestCase(0.75f, 0.75f)]
        [TestCase(5f, 1f)]
        [TestCase(float.NaN, 0.8f)]
        public void Settings_Clamp(float radius, float expected)
        {
            var settings = new VisorSettings { CurveRadius = radius };
            settings.Clamp();
            Assert.AreEqual(expected, settings.CurveRadius, 1e-6f);
        }

        [Test]
        public void AppState_Normalise_RepairsAMissingVisor()
        {
            var state = new AppState { Visor = null };
            state.Normalise();
            Assert.AreEqual(VisorSettings.DefaultCurveRadius, state.Visor.CurveRadius, 1e-6f);
        }

        [Test]
        public void Raycast_FromALowHandOutsideTheSphere_ReachesAReadoutAsItsSecondHit()
        {
            // The HUD brought close (distance 0.6) puts a lowered hand outside the sphere, under the glass.
            const float radius = 0.8f;
            var hand = new Vector3(0.15f, -0.75f, -0.55f);
            Vector3 target = VisorSurface.Bend(0f, 100f, 0f, radius);
            Vector3 aim = Vector3.Normalize(target - hand);

            float u, v, distance;
            Assert.IsTrue(VisorSurface.Raycast(hand, aim, 0f, radius, out u, out v, out distance));
            Assert.Less(v, -200f, "The first hit is bare glass far below the sections.");

            Assert.IsTrue(VisorSurface.Raycast(hand, aim, 0f, radius, true, out u, out v, out distance));
            Assert.AreEqual(0f, u, 0.5f);
            Assert.AreEqual(100f, v, 0.5f);
            Assert.AreEqual(Vector3.Distance(hand, target), distance, 1e-3f);
        }

        [Test]
        public void Raycast_FromTheEye_HasNoSecondHit()
        {
            float u, v, distance;
            Assert.IsFalse(VisorSurface.Raycast(Eye, new Vector3(0.1f, 0f, 1f), 0f, 0.8f, true, out u, out v, out distance));
        }
    }
}
