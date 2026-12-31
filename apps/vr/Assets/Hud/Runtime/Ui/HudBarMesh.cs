using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A whole gauge as one mesh: hairlines where it is unlit; lit segments with a bright core strip;
    /// a thin dark edge against bright walls; and a soft skirt of light around the lit run, drawn
    /// beyond the rectangle. <see cref="Graphic.color"/> is the lit colour.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudBarMesh : MaskableGraphic, IRevealable
    {
        /// <summary>Shares of the thickness: the unlit hairline and the core strip.</summary>
        const float UnlitShare = 0.3f, CoreShare = 0.4f;
        const float EdgeWidth = 0.9f;
        /// <summary>Reach of the light as a share of the thickness, held within limits.</summary>
        const float ReachShare = 1.1f, MinReach = 3f, MaxReach = 10f;
        const float SkirtAlpha = 0.6f;

        bool vertical;
        int segments;
        float gap, barCore, glow;
        Color unlit, edge, hot;
        float value, reveal = 1f;

        internal void Style(bool isVertical, int segmentCount, float segmentGap, Color unlitColor, Color edgeColor,
            Color hotColor, float coreMix, float glowStrength)
        {
            vertical = isVertical;
            segments = segmentCount;
            gap = segmentGap;
            unlit = unlitColor;
            edge = edgeColor;
            hot = hotColor;
            barCore = coreMix;
            glow = glowStrength;
            SetVerticesDirty();
        }

        /// <summary>The filled fraction, 0 to 1.</summary>
        internal float Value
        {
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, this.value)) return;
                this.value = value;
                SetVerticesDirty();
            }
        }

        public float Reveal
        {
            set
            {
                value = Mathf.Clamp01(value);
                if (value == reveal) return;
                reveal = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect area = GetPixelAdjustedRect();
            float length = vertical ? area.height : area.width;
            float thickness = vertical ? area.width : area.height;
            if (length <= 0f || thickness <= 0f) return;

            float shown = value * reveal;
            int count = Mathf.Max(1, segments);
            float cell = length / count;
            float space = segments > 0 ? Mathf.Min(gap, cell * 0.5f) : 0f;
            int lit = 0;
            if (shown > 0f && segments > 0) lit = Mathf.Clamp(Mathf.CeilToInt(shown * count - 0.0001f), 1, count);
            // How far along the lit run ends.
            float end = segments > 0 ? (lit > 0 ? lit * cell - space * 0.5f : 0f) : shown * length;
            float thin = Mathf.Min(thickness, Mathf.Max(1f, thickness * UnlitShare));
            int rest = segments > 0 ? count - lit : (end < length ? 1 : 0);
            int pieces = segments > 0 ? lit : (end > 0f ? 1 : 0);
            Vector2 centre, half;

            // Every dark edge, then the light, then the fills: an edge drawn over the light would cut
            // a dark gap between the bar and its glow.
            for (int i = 0; i < pieces + rest; i++)
            {
                Segment(area, i, pieces, cell, space, end, length, i < pieces ? thickness : thin, out centre, out half);
                MeshQuads.Fade(vh, centre, Vector2.right, half, EdgeWidth, edge);
            }
            if (glow > 0f && end > 0f)
            {
                Color light = color;
                light.a *= glow * SkirtAlpha;
                Place(area, space * 0.5f, end, thickness, out centre, out half);
                MeshQuads.Glow(vh, centre, Vector2.right, half, Mathf.Clamp(thickness * ReachShare, MinReach, MaxReach), light);
            }

            Color core = Color.Lerp(color, hot, barCore);
            core.a = color.a;
            for (int i = 0; i < pieces + rest; i++)
            {
                bool on = i < pieces;
                Segment(area, i, pieces, cell, space, end, length, on ? thickness : thin, out centre, out half);
                MeshQuads.Box(vh, centre, Vector2.right, half, on ? color : unlit);
                if (!on) continue;
                Segment(area, i, pieces, cell, space, end, length, thickness * CoreShare, out centre, out half);
                MeshQuads.Box(vh, centre, Vector2.right, half, core);
            }
        }

        /// <summary>
        /// The <paramref name="i"/>th stretch of the bar: the lit ones first. A continuous bar has at
        /// most one lit and one unlit stretch, which meet at <paramref name="end"/>.
        /// </summary>
        void Segment(Rect area, int i, int lit, float cell, float space, float end, float length, float thickness,
            out Vector2 centre, out Vector2 half)
        {
            float from, to;
            if (segments > 0)
            {
                from = i * cell + space * 0.5f;
                to = (i + 1) * cell - space * 0.5f;
            }
            else
            {
                from = i < lit ? 0f : end;
                to = i < lit ? end : length;
            }
            Place(area, from, to, thickness, out centre, out half);
        }

        void Place(Rect area, float from, float to, float thickness, out Vector2 centre, out Vector2 half)
        {
            float along = (from + to) * 0.5f, size = (to - from) * 0.5f;
            centre = vertical ? new Vector2(area.center.x, area.yMin + along) : new Vector2(area.xMin + along, area.center.y);
            half = vertical ? new Vector2(thickness * 0.5f, size) : new Vector2(size, thickness * 0.5f);
        }
    }
}
