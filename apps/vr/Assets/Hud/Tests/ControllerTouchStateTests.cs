using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class ControllerTouchStateTests
    {
        [Test]
        public void Pressed_Buttons_Drive_The_Animator()
        {
            var p = ControllerTouchState.Resolve(new ControllerInput { PrimaryPressed = true, Trigger = 0.5f, StickX = -2f }, true);
            Assert.AreEqual(1f, p.Button1);
            Assert.AreEqual(0f, p.Button2);
            Assert.AreEqual(0.5f, p.Trigger);
            Assert.AreEqual(-1f, p.JoyX);
        }

        [Test]
        public void Menu_Moves_Only_On_The_Left()
        {
            var i = new ControllerInput { MenuPressed = true };
            Assert.AreEqual(1f, ControllerTouchState.Resolve(i, true).Button3);
            Assert.AreEqual(0f, ControllerTouchState.Resolve(i, false).Button3);
        }

        [Test]
        public void Touch_Lights_Its_Mark()
        {
            var p = ControllerTouchState.Resolve(new ControllerInput { SecondaryTouched = true, ThumbrestTouched = true }, false);
            Assert.AreEqual(ControllerTouch.Secondary | ControllerTouch.Thumbrest, p.Marks);
        }

        [Test]
        public void A_Press_Without_Touch_Still_Marks()
        {
            Assert.AreEqual(ControllerTouch.Primary,
                ControllerTouchState.Resolve(new ControllerInput { PrimaryPressed = true }, true).Marks);
        }

        [Test]
        public void Stick_And_Trigger_Mark_Past_Their_Thresholds()
        {
            Assert.AreEqual(ControllerTouch.None,
                ControllerTouchState.Resolve(new ControllerInput { StickX = 0.05f, Trigger = 0.02f }, true).Marks);
            Assert.AreEqual(ControllerTouch.Thumbstick | ControllerTouch.Trigger,
                ControllerTouchState.Resolve(new ControllerInput { StickY = 0.5f, Trigger = 0.3f }, true).Marks);
        }

        [Test]
        public void NaN_Reads_As_Zero()
        {
            var p = ControllerTouchState.Resolve(
                new ControllerInput { Trigger = float.NaN, Grip = float.NaN, StickX = float.NaN }, true);
            Assert.AreEqual(0f, p.Trigger);
            Assert.AreEqual(0f, p.Grip);
            Assert.AreEqual(0f, p.JoyX);
            Assert.AreEqual(ControllerTouch.None, p.Marks);
        }
    }
}
