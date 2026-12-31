using System;

namespace Hud.Core
{
    /// <summary>The controls of one controller that can show a touch mark.</summary>
    [Flags]
    public enum ControllerTouch { None = 0, Primary = 1, Secondary = 2, Thumbstick = 4, Thumbrest = 8, Trigger = 16 }

    /// <summary>What one controller reports in one frame.</summary>
    public struct ControllerInput
    {
        public bool PrimaryTouched, SecondaryTouched, ThumbstickTouched, ThumbrestTouched, TriggerTouched;
        public bool PrimaryPressed, SecondaryPressed, MenuPressed;
        public float Trigger, Grip, StickX, StickY;
    }

    /// <summary>The values for the model's animator, and the marks to light.</summary>
    public struct ControllerPose
    {
        public float Button1, Button2, Button3, Trigger, Grip, JoyX, JoyY;
        public ControllerTouch Marks;
    }

    public static class ControllerTouchState
    {
        const float StickMarkAt = 0.1f;
        const float TriggerMarkAt = 0.05f;

        /// <summary>
        /// Animator values clamped (0..1, stick -1..1, NaN to 0) and the marks to light. A pressed
        /// control is also marked.
        /// </summary>
        public static ControllerPose Resolve(ControllerInput input, bool leftHand)
        {
            var pose = new ControllerPose
            {
                Button1 = input.PrimaryPressed ? 1f : 0f,
                Button2 = input.SecondaryPressed ? 1f : 0f,
                // The right hand's third button is Meta's own and is reserved by the system.
                Button3 = leftHand && input.MenuPressed ? 1f : 0f,
                Trigger = Clamp(input.Trigger, 0f, 1f),
                Grip = Clamp(input.Grip, 0f, 1f),
                JoyX = Clamp(input.StickX, -1f, 1f),
                JoyY = Clamp(input.StickY, -1f, 1f)
            };

            var marks = ControllerTouch.None;
            if (input.PrimaryTouched || input.PrimaryPressed) marks |= ControllerTouch.Primary;
            if (input.SecondaryTouched || input.SecondaryPressed) marks |= ControllerTouch.Secondary;
            if (input.ThumbstickTouched || pose.JoyX * pose.JoyX + pose.JoyY * pose.JoyY > StickMarkAt * StickMarkAt)
                marks |= ControllerTouch.Thumbstick;
            if (input.ThumbrestTouched) marks |= ControllerTouch.Thumbrest;
            if (input.TriggerTouched || pose.Trigger > TriggerMarkAt) marks |= ControllerTouch.Trigger;
            pose.Marks = marks;
            return pose;
        }

        static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value)) return 0f;
            return value < min ? min : value > max ? max : value;
        }
    }
}
