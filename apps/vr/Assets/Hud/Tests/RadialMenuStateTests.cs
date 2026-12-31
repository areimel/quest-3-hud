using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class RadialMenuStateTests
    {
        private static RadialMenuState OpenAtTheRight()
        {
            var menu = new RadialMenuState();
            menu.Update(1f, 0f, 4, true);
            return menu;
        }

        private static void AssertShutWithoutAPick(RadialMenuState menu, RadialStep step)
        {
            Assert.IsTrue(step.Closed);
            Assert.That(step.Picked, Is.EqualTo(-1));
            Assert.IsFalse(menu.IsOpen);
            Assert.That(menu.Pointed, Is.EqualTo(-1));
        }

        [Test]
        public void A_Stick_On_Its_Way_Back_Keeps_The_Pointed_Slot()
        {
            var state = new RadialMenuState();
            state.Update(0f, 1f, 4, true);
            // Springing back, the stick swings to the right while already under the pointing tilt.
            var step = state.Update(0.4f, 0f, 4, true);
            Assert.IsFalse(step.PointedChanged);
            Assert.AreEqual(0, state.Pointed);
            Assert.AreEqual(0, state.Update(0f, 0f, 4, true).Picked);
        }

        [Test]
        public void StartsShut()
        {
            var menu = new RadialMenuState();

            Assert.IsFalse(menu.IsOpen);
            Assert.That(menu.Pointed, Is.EqualTo(-1));
        }

        [Test]
        public void OpensOnlyPastTheThreshold()
        {
            var menu = new RadialMenuState();

            RadialStep resting = menu.Update(0f, 0.5f, 4, true);
            Assert.IsFalse(resting.Opened);
            Assert.IsFalse(menu.IsOpen);
            Assert.That(resting.Picked, Is.EqualTo(-1));

            RadialStep tilted = menu.Update(0.6f, 0f, 4, true);
            Assert.IsTrue(tilted.Opened);
            Assert.IsTrue(tilted.PointedChanged);
            Assert.IsFalse(tilted.Closed);
            Assert.That(tilted.Picked, Is.EqualTo(-1));
            Assert.IsTrue(menu.IsOpen);
            Assert.That(menu.Pointed, Is.EqualTo(1));
        }

        [TestCase(false, 4)]
        [TestCase(true, 0)]
        public void StaysShut_WhenNotAllowedOrEmpty(bool allowed, int count)
        {
            var menu = new RadialMenuState();

            RadialStep step = menu.Update(0f, 1f, count, allowed);

            Assert.IsFalse(step.Opened);
            Assert.IsFalse(menu.IsOpen);
            Assert.That(step.Picked, Is.EqualTo(-1));
        }

        [Test]
        public void StaysOpenBetweenTheThresholds()
        {
            RadialMenuState menu = OpenAtTheRight();

            RadialStep step = menu.Update(0.4f, 0f, 4, true);

            Assert.IsTrue(menu.IsOpen);
            Assert.IsFalse(step.Closed);
            Assert.IsFalse(step.PointedChanged);
            Assert.That(step.Picked, Is.EqualTo(-1));
        }

        [Test]
        public void ReportsAChangeOfSlotOnce()
        {
            RadialMenuState menu = OpenAtTheRight();

            Assert.IsTrue(menu.Update(0f, -1f, 4, true).PointedChanged);
            Assert.That(menu.Pointed, Is.EqualTo(2));
            Assert.IsFalse(menu.Update(0f, -1f, 4, true).PointedChanged);
        }

        [Test]
        public void LettingGoPicksTheLastPointedSlot()
        {
            RadialMenuState menu = OpenAtTheRight();

            // The stick springs back past the centre: where it rests does not matter.
            RadialStep step = menu.Update(-0.2f, 0f, 4, true);

            Assert.IsTrue(step.Closed);
            Assert.That(step.Picked, Is.EqualTo(1));
            Assert.IsFalse(menu.IsOpen);
            Assert.That(menu.Pointed, Is.EqualTo(-1));
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void BeingDisallowedShutsWithoutAPick(float tilt)
        {
            RadialMenuState menu = OpenAtTheRight();

            AssertShutWithoutAPick(menu, menu.Update(tilt, 0f, 4, false));
        }

        [Test]
        public void AnEmptiedListShutsWithoutAPick()
        {
            RadialMenuState menu = OpenAtTheRight();

            AssertShutWithoutAPick(menu, menu.Update(1f, 0f, 0, true));
        }

        [Test]
        public void AShrunkListForgetsASlotThatIsGone()
        {
            var menu = new RadialMenuState();
            menu.Update(-1f, 0f, 4, true);

            RadialStep step = menu.Update(-1f, 0f, 2, true);

            Assert.IsTrue(step.PointedChanged);
            Assert.That(menu.Pointed, Is.InRange(0, 1));
        }

        [Test]
        public void LettingGoAsTheListShrinksPicksNothingThatIsGone()
        {
            var menu = new RadialMenuState();
            menu.Update(-1f, 0f, 4, true);

            AssertShutWithoutAPick(menu, menu.Update(0f, 0f, 2, true));
        }
    }
}
