using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>A progress bar created by <see cref="Ui.Bar"/>: segmented or continuous per theme.</summary>
    public sealed class HudBar
    {
        const float UnlitAlpha = 0.22f;

        readonly Image[] segments;      // null for a continuous bar
        readonly Image track;
        readonly RectTransform fill;
        readonly Image fillImage;
        Color color;
        float value = -1f;

        public RectTransform Root { get; }

        internal HudBar(RectTransform root, Image[] segments, Image track, Image fillImage, Color color)
        {
            Root = root;
            this.segments = segments;
            this.track = track;
            this.fillImage = fillImage;
            fill = fillImage != null ? fillImage.rectTransform : null;
            this.color = color;
            Set(0f);
        }

        public void SetColor(Color c)
        {
            if (c == color) return;
            color = c;
            float v = value;
            value = -1f;
            Set(v);
        }

        /// <summary>Sets the filled fraction, 0 to 1.</summary>
        public void Set(float value01)
        {
            value01 = Mathf.Clamp01(value01);
            if (Mathf.Approximately(value01, value)) return;
            value = value01;

            if (segments != null)
            {
                int lit = value01 <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(value01 * segments.Length - 0.0001f), 1, segments.Length);
                for (int i = 0; i < segments.Length; i++)
                {
                    Color c = color;
                    if (i >= lit) c.a *= UnlitAlpha;
                    segments[i].color = c;
                }
                return;
            }

            Color trackColor = color;
            trackColor.a *= UnlitAlpha;
            track.color = trackColor;
            fillImage.color = color;
            fill.anchorMax = new Vector2(value01, 1f);
        }
    }
}
