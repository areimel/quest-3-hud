using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A thin gauge created by <see cref="Ui.Bar"/> or <see cref="Ui.Gauge"/>: segmented or continuous
    /// per theme, filling from the left or the bottom. The unlit part is a hairline and the lit part is
    /// full thickness, so the level reads without relying on colour.
    /// </summary>
    public sealed class HudBar
    {
        const float UnlitThickness = 0.3f;

        readonly Image[] segments;      // null for a continuous bar
        readonly RectTransform fill;
        readonly Image fillImage;
        readonly Color unlit;
        readonly bool vertical;
        Color color;
        float value = -1f;

        public RectTransform Root { get; }

        internal HudBar(RectTransform root, Image[] segments, Image track, Image fillImage, Color color, Color unlit, bool vertical)
        {
            Root = root;
            this.segments = segments;
            this.fillImage = fillImage;
            this.color = color;
            this.unlit = unlit;
            this.vertical = vertical;
            fill = fillImage != null ? fillImage.rectTransform : null;
            if (track != null)
            {
                track.color = unlit;
                SetThickness(track.rectTransform, UnlitThickness);
            }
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
                    segments[i].color = i < lit ? color : unlit;
                    SetThickness(segments[i].rectTransform, i < lit ? 1f : UnlitThickness);
                }
                return;
            }

            fillImage.color = color;
            fill.anchorMax = vertical ? new Vector2(1f, value01) : new Vector2(value01, 1f);
        }

        /// <summary>Centres an element across the bar at a share of its thickness.</summary>
        void SetThickness(RectTransform rt, float share)
        {
            Vector2 min = rt.anchorMin, max = rt.anchorMax;
            int across = vertical ? 0 : 1;
            min[across] = 0.5f - share * 0.5f;
            max[across] = 0.5f + share * 0.5f;
            rt.anchorMin = min;
            rt.anchorMax = max;
        }
    }
}
