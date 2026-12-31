using System;

namespace Hud.Core
{
    /// <summary>What a pointer is aimed at: off the HUD, on bare glass, on something pressable.</summary>
    public enum PointerTarget { None, Glass, Control }

    /// <summary>Sizes, strengths and fades of the pointer: the ray, its landing dot and its haptics.</summary>
    public static class PointerMath
    {
        /// <summary>How wide the dot looks, at any distance within the clamp.</summary>
        public const float CursorDegrees = 0.7f;
        public const float MinCursorMetres = 0.004f, MaxCursorMetres = 0.04f;
        /// <summary>Share of its size the dot keeps when fully pressed.</summary>
        public const float PressedScale = 0.83f;
        /// <summary>Length of the ray while it points off the HUD.</summary>
        public const float ControllerStubMetres = 0.2f, HandStubMetres = 0.15f;
        public const float LineStartWidth = 0.003f, LineEndWidth = 0.002f;
        public const float LineAlpha = 0.8f, StubAlpha = 0.35f, GlassCursorAlpha = 0.45f;
        public const float HoverHapticAmplitude = 0.15f, HoverHapticSeconds = 0.01f;
        public const float PressHapticAmplitude = 0.4f, PressHapticSeconds = 0.02f;

        /// <summary>Diameter in metres of a dot <see cref="CursorDegrees"/> wide seen from this far.</summary>
        public static float CursorDiameter(float eyeDistanceMetres)
        {
            // Written so that NaN, which fails every comparison, takes the minimum.
            if (!(eyeDistanceMetres > 0f)) return MinCursorMetres;
            float diameter = (float)(2.0 * eyeDistanceMetres * Math.Tan(CursorDegrees * Math.PI / 360.0));
            return Math.Max(MinCursorMetres, Math.Min(MaxCursorMetres, diameter));
        }

        /// <summary>1 at rest, <see cref="PressedScale"/> fully pressed; press is held to 0..1.</summary>
        public static float PressScale(float press)
        {
            if (!(press > 0f)) return 1f;
            return 1f + (PressedScale - 1f) * Math.Min(press, 1f);
        }

        public static float CursorAlpha(PointerTarget target)
        {
            switch (target)
            {
                case PointerTarget.Control: return 1f;
                case PointerTarget.Glass: return GlassCursorAlpha;
                default: return 0f;
            }
        }

        public static float StubLength(bool hand) { return hand ? HandStubMetres : ControllerStubMetres; }
    }
}
