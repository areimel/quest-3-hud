using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class HeadingMathTests
    {
        private const float Tolerance = 0.001f;

        [TestCase(0f, 0f)]
        [TestCase(360f, 0f)]
        [TestCase(725f, 5f)]
        [TestCase(-90f, 270f)]
        [TestCase(-720f, 0f)]
        [TestCase(-0.000001f, 0f)]
        public void Normalize360_Wraps(float input, float expected)
        {
            Assert.That(HeadingMath.Normalize360(input), Is.EqualTo(expected).Within(Tolerance));
        }

        [TestCase(350f, 10f, 20f)]
        [TestCase(10f, 350f, -20f)]
        [TestCase(0f, 180f, 180f)]
        [TestCase(180f, 0f, 180f)]
        [TestCase(-90f, 90f, 180f)]
        [TestCase(90f, 89f, -1f)]
        public void DeltaDegrees_IsShortestSigned(float from, float to, float expected)
        {
            Assert.That(HeadingMath.DeltaDegrees(from, to), Is.EqualTo(expected).Within(Tolerance));
        }

        [TestCase(90f, 0f, 90f)]
        [TestCase(0f, 90f, 270f)]
        [TestCase(-30f, 0f, 330f)]
        [TestCase(10f, -20f, 30f)]
        public void Heading_IsYawRelativeToNorth(float yaw, float north, float expected)
        {
            Assert.That(HeadingMath.Heading(yaw, north), Is.EqualTo(expected).Within(Tolerance));
        }

        [TestCase(0f, "N")]
        [TestCase(22.4f, "N")]
        [TestCase(22.5f, "NE")]
        [TestCase(90f, "E")]
        [TestCase(135f, "SE")]
        [TestCase(180f, "S")]
        [TestCase(225f, "SW")]
        [TestCase(270f, "W")]
        [TestCase(315f, "NW")]
        [TestCase(340f, "N")]
        [TestCase(-45f, "NW")]
        public void Cardinal_PicksNearestLabel(float heading, string expected)
        {
            Assert.That(HeadingMath.Cardinal(heading), Is.EqualTo(expected));
        }

        [TestCase(45f, "045\u00B0")]
        [TestCase(0f, "000\u00B0")]
        [TestCase(360f, "000\u00B0")]
        [TestCase(359.6f, "000\u00B0")]
        [TestCase(359.4f, "359\u00B0")]
        [TestCase(-1f, "359\u00B0")]
        public void FormatBearing_UsesThreeDigits(float heading, string expected)
        {
            Assert.That(HeadingMath.FormatBearing(heading), Is.EqualTo(expected));
        }

        [Test]
        public void VisibleTicks_WrapsAcrossNorthLeftToRight()
        {
            var ticks = HeadingMath.VisibleTicks(0f, 60f, 15);

            Assert.That(ticks.Select(t => t.Bearing), Is.EqualTo(new[] { 330, 345, 0, 15, 30 }));
            Assert.That(ticks.Select(t => t.OffsetDegrees), Is.EqualTo(new[] { -30f, -15f, 0f, 15f, 30f }).Within(Tolerance));
        }

        [Test]
        public void VisibleTicks_OffsetsAreRelativeToHeading()
        {
            var ticks = HeadingMath.VisibleTicks(352f, 40f, 15);

            Assert.That(ticks.Select(t => t.Bearing), Is.EqualTo(new[] { 345, 0 }));
            Assert.That(ticks[0].OffsetDegrees, Is.EqualTo(-7f).Within(Tolerance));
            Assert.That(ticks[1].OffsetDegrees, Is.EqualTo(8f).Within(Tolerance));
        }

        [Test]
        public void VisibleTicks_LabelsOnlyMultiplesOf45()
        {
            var ticks = HeadingMath.VisibleTicks(45f, 30f, 15);

            Assert.That(ticks.Select(t => t.Label), Is.EqualTo(new[] { "", "NE", "" }));
            Assert.That(ticks.Select(t => t.Major), Is.EqualTo(new[] { false, true, false }));
        }

        [Test]
        public void VisibleTicks_FullCircleHasNoRepeats()
        {
            var ticks = HeadingMath.VisibleTicks(0f, 720f, 15);

            Assert.That(ticks.Count, Is.EqualTo(24));
            Assert.That(ticks.Select(t => t.Bearing).Distinct().Count(), Is.EqualTo(24));
            Assert.That(ticks[ticks.Count - 1].Bearing, Is.EqualTo(180));
        }

        [TestCase(90f, 0)]
        [TestCase(90f, -15)]
        [TestCase(-1f, 15)]
        public void VisibleTicks_InvalidArgumentsGiveEmptyList(float window, int step)
        {
            Assert.That(HeadingMath.VisibleTicks(0f, window, step), Is.Empty);
        }
    }
}
