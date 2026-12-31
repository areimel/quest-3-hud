using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class RadialMenuMathTests
    {
        /// <summary>A full tilt at an angle in degrees, clockwise from up.</summary>
        private static int At(double degrees, int count, int previous = -1)
        {
            double radians = degrees * Math.PI / 180.0;
            return RadialMenuMath.SlotAt((float)Math.Sin(radians), (float)Math.Cos(radians), count, previous);
        }

        [TestCase(0f, 1f, 0)]
        [TestCase(1f, 0f, 1)]
        [TestCase(0f, -1f, 2)]
        [TestCase(-1f, 0f, 3)]
        public void SlotAt_GoesClockwiseFromTheTop(float x, float y, int expected)
        {
            Assert.That(RadialMenuMath.SlotAt(x, y, 4, -1), Is.EqualTo(expected));
        }

        [TestCase(35.0, 0)]
        [TestCase(37.0, 1)]
        [TestCase(325.0, 0)]
        [TestCase(323.0, 4)]
        [TestCase(181.0, 3)]
        public void SlotAt_SplitsIntoEqualWedges(double degrees, int expected)
        {
            Assert.That(At(degrees, 5), Is.EqualTo(expected));
        }

        // Four slots: slot 0 ends at 45 degrees and holds to 53.
        [TestCase(52.0, 0, 0)]
        [TestCase(54.0, 0, 1)]
        [TestCase(38.0, 1, 1)]
        [TestCase(36.0, 1, 0)]
        [TestCase(308.0, 0, 0)]
        [TestCase(306.0, 0, 3)]
        public void SlotAt_HoldsThePreviousSlotPastItsEdge(double degrees, int previous, int expected)
        {
            Assert.That(At(degrees, 4, previous), Is.EqualTo(expected));
        }

        [TestCase(-1)]
        [TestCase(4)]
        [TestCase(99)]
        public void SlotAt_IgnoresAPreviousThatIsNoSlot(int previous)
        {
            Assert.That(At(90.0, 4, previous), Is.EqualTo(1));
        }

        [Test]
        public void SlotAt_HandlesNoneAndOne()
        {
            Assert.That(At(90.0, 0), Is.EqualTo(-1));
            Assert.That(At(90.0, -1), Is.EqualTo(-1));
            Assert.That(At(180.0, 1), Is.EqualTo(0));
        }

        [TestCase(0, 0f, 1f)]
        [TestCase(1, 1f, 0f)]
        [TestCase(2, 0f, -1f)]
        [TestCase(3, -1f, 0f)]
        public void Direction_PointsAtTheSlotsMiddle(int index, float expectedX, float expectedY)
        {
            RadialMenuMath.Direction(index, 4, out float x, out float y);

            Assert.That(x, Is.EqualTo(expectedX).Within(1e-5f));
            Assert.That(y, Is.EqualTo(expectedY).Within(1e-5f));
        }

        [Test]
        public void Direction_AgreesWithSlotAt()
        {
            for (var count = 1; count <= MenuSlots.MaxSlots; count++)
            {
                for (var i = 0; i < count; i++)
                {
                    RadialMenuMath.Direction(i, count, out float x, out float y);
                    Assert.That(RadialMenuMath.SlotAt(x, y, count, -1), Is.EqualTo(i), i + " of " + count);
                }
            }
        }
    }
}
