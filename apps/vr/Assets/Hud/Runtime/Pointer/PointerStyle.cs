using Hud.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Hud
{
    /// <summary>
    /// The look of a pointer ray, written into the rig's own line visual: straight and solid all the
    /// way to what it hits, and a short faint stub while it points at nothing.
    /// </summary>
    public static class PointerStyle
    {
        /// <summary>Share of the ray over which it fades in from the hand.</summary>
        const float FadeIn = 0.15f;
        const float RetractSeconds = 0.1f;

        public static void Apply(CurveVisualController line, Color accent, bool hand)
        {
            line.customizeLinePropertiesForState = true;
            // Off a hit the line goes back to the stub at once, instead of keeping the last length.
            line.lineDynamicsMode = LineDynamicsMode.RetractOnHitLoss;
            line.retractDelay = 0f;
            line.retractDuration = RetractSeconds;
            line.restingVisualLineLength = PointerMath.StubLength(hand);

            Hit(line.uiHitProperties, accent);
            Hit(line.uiPressHitProperties, Color.white);
            Hit(line.hoverHitProperties, accent);
            Hit(line.selectHitProperties, accent);

            Shape(line.noValidHitProperties);
            line.noValidHitProperties.gradient = Fade(accent,
                new GradientAlphaKey(PointerMath.StubAlpha, 0f), new GradientAlphaKey(0f, 1f));
        }

        static void Hit(LineProperties properties, Color color)
        {
            Shape(properties);
            properties.gradient = Fade(color, new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(PointerMath.LineAlpha, FadeIn), new GradientAlphaKey(PointerMath.LineAlpha, 1f));
        }

        static void Shape(LineProperties properties)
        {
            properties.smoothlyCurveLine = false;
            properties.lineBendRatio = 1f;
            properties.adjustWidth = true;
            properties.startWidth = PointerMath.LineStartWidth;
            properties.endWidth = PointerMath.LineEndWidth;
            properties.endWidthScaleDistanceFactor = 0f;
            properties.adjustGradient = true;
        }

        static Gradient Fade(Color color, params GradientAlphaKey[] alphas)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) }, alphas);
            return gradient;
        }
    }
}
