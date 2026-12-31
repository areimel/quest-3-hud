using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A ring gauge created by <see cref="Ui.Dial"/>: three quarters of a circle with the gap at the
    /// bottom, filling clockwise from the bottom left. As on <see cref="HudBar"/>, the unlit part is a
    /// hairline and the lit part is thicker, so the level reads without relying on colour.
    /// </summary>
    public sealed class HudDial
    {
        /// <summary>Share of a full circle the gauge covers.</summary>
        internal const float Sweep = 0.75f;

        readonly Ui ui;
        readonly Image fill, core;
        readonly RevealFill reveal;
        float value = -1f;

        public RectTransform Root { get; }
        /// <summary>The label in the middle of the ring, for the caller to write.</summary>
        public TMP_Text Value { get; }

        internal HudDial(Ui ui, RectTransform root, TMP_Text value, Image fill, Image core, RevealFill reveal)
        {
            this.ui = ui;
            Root = root;
            Value = value;
            this.fill = fill;
            this.core = core;
            this.reveal = reveal;
            Set(0f);
        }

        public void SetColor(Color c)
        {
            if (c == fill.color) return;
            fill.color = c;
            core.color = ui.CoreOf(c);
        }

        /// <summary>Sets the filled fraction, 0 to 1.</summary>
        public void Set(float value01)
        {
            value01 = Mathf.Clamp01(value01);
            if (Mathf.Approximately(value01, value)) return;
            value = value01;
            reveal.Amount = value01 * Sweep;
        }
    }
}
