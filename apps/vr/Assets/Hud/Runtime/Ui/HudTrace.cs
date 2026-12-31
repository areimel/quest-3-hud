using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A small history graph created by <see cref="Ui.Trace"/>: a glowing line with a bright head dot
    /// and a faint fill under it, over a quarter grid and a hairline baseline, drawn as one mesh. The newest point is at the right and the width always
    /// stands for <see cref="Capacity"/> points, so a short history does not stretch. A missing point
    /// leaves a gap. <see cref="Graphic.color"/> is the line's colour.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudTrace : MaskableGraphic, IRevealable
    {
        public const int Capacity = ResourceSnapshot.HistorySeconds;

        const float FillAlpha = 0.18f;
        /// <summary>Shares of the line's thickness: the baseline, and the soft edge either side.</summary>
        const float BaselineShare = 0.5f, FeatherShare = 0.5f;
        /// <summary>Half widths of the dark edge and of the light, in half thicknesses.</summary>
        const float EdgeReach = 2.2f, GlowHalf = 3.6f;
        const float GlowAlpha = 0.55f;
        /// <summary>Grid lines at quarters of the height (values) and width (time).</summary>
        const float GridAlpha = 0.28f, GridWidth = 0.6f;
        /// <summary>Head dot, its dark edge and its light, in line thicknesses.</summary>
        const float DotRadius = 1f, DotEdge = 0.6f, DotReach = 3f;
        /// <summary>Longest a joint may reach, in half thicknesses, so that a spike grows no horn.</summary>
        const float MiterLimit = 2f;

        readonly float[] values = new float[Capacity];     // NaN is a gap
        readonly Vector2[] at = new Vector2[Capacity];
        int count, shown;
        float thickness = 1f, coreMix, glow;
        float reveal = 1f;
        Color baseline = Color.clear, edge = Color.clear, hot = Color.white;

        internal void Style(float lineThickness, Color baselineColor, Color edgeColor, Color hotColor, float core,
            float glowStrength)
        {
            thickness = lineThickness;
            baseline = baselineColor;
            edge = edgeColor;
            hot = hotColor;
            coreMix = core;
            glow = glowStrength;
            SetVerticesDirty();
        }

        /// <summary>An entrance draws the history in, oldest first.</summary>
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

        /// <summary>Values 0 to 1, oldest first; null is a gap. Only the last <see cref="Capacity"/> show.</summary>
        public void Set(IReadOnlyList<float?> points)
        {
            int total = points == null ? 0 : points.Count;
            int kept = Mathf.Min(total, Capacity);
            bool changed = kept != count;
            count = kept;
            for (int i = 0; i < kept; i++)
            {
                float? point = points[total - kept + i];
                float value = point.HasValue ? Mathf.Clamp01(point.Value) : float.NaN;
                if (value.Equals(values[i])) continue;
                values[i] = value;
                changed = true;
            }
            if (changed) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect area = GetPixelAdjustedRect();
            float half = thickness * 0.5f;
            float step = area.width / (Capacity - 1);
            float travel = Mathf.Max(0f, area.height - thickness);
            for (int i = 0; i < count; i++)
                at[i] = new Vector2(area.xMax - (count - 1 - i) * step, area.yMin + half + values[i] * travel);
            shown = Mathf.CeilToInt(count * reveal);

            DrawGrid(vh, area);
            Color under = color;
            under.a *= FillAlpha;
            for (int i = 0; i + 1 < shown; i++)
            {
                if (!Has(i) || !Has(i + 1)) continue;
                Color foot = under;
                foot.a = 0f;
                MeshQuads.Quad(vh, at[i], new Vector2(at[i].x, area.yMin),
                    new Vector2(at[i + 1].x, area.yMin), at[i + 1], under, foot);
            }

            float line = thickness * BaselineShare;
            Add(vh, new Vector2(area.xMin, area.yMin), new Vector2(area.xMin, area.yMin + line),
                new Vector2(area.xMax, area.yMin + line), new Vector2(area.xMax, area.yMin), baseline);

            // Whole passes, so that one segment's dark edge never lies over its neighbour's line.
            Color light = color;
            light.a *= glow * GlowAlpha;
            for (int i = 0; i + 1 < shown; i++) Soft(vh, i, EdgeReach, edge);
            if (glow > 0f) for (int i = 0; i + 1 < shown; i++) Soft(vh, i, GlowHalf, light);

            Color bright = Color.Lerp(color, hot, coreMix * 0.5f);
            bright.a = color.a;
            for (int i = 0; i < shown; i++)
            {
                if (!Has(i)) continue;
                if (i + 1 < shown && Has(i + 1)) Stroke(vh, at[i], at[i + 1], Joint(i, i), Joint(i + 1, i), bright);
                else if (!Has(i - 1) && !Has(i + 1))
                {
                    // A lone point between gaps still shows, as a dot.
                    var across = new Vector2(half, 0f);
                    Stroke(vh, at[i] - across, at[i] + across, new Vector2(0f, half), new Vector2(0f, half), bright);
                }
            }
            DrawHead(vh);
        }

        void DrawGrid(VertexHelper vh, Rect area)
        {
            Color faint = baseline;
            faint.a *= GridAlpha;
            for (int quarter = 1; quarter <= 4; quarter++)
            {
                float y = area.yMin + area.height * quarter * 0.25f;
                MeshQuads.Box(vh, new Vector2(area.center.x, y - GridWidth * 0.5f), Vector2.right,
                    new Vector2(area.width * 0.5f, GridWidth * 0.5f), faint);
                if (quarter == 4) continue;
                float x = area.xMin + area.width * quarter * 0.25f;
                MeshQuads.Box(vh, new Vector2(x, area.center.y), Vector2.right,
                    new Vector2(GridWidth * 0.5f, area.height * 0.5f), faint);
            }
        }

        /// <summary>A wide band along one segment, fading from its middle to nothing.</summary>
        void Soft(VertexHelper vh, int i, float width, Color tint)
        {
            if (!Has(i) || !Has(i + 1)) return;
            Vector2 from = at[i], to = at[i + 1];
            Vector2 fromEdge = Joint(i, i) * width, toEdge = Joint(i + 1, i) * width;
            Color clear = tint;
            clear.a = 0f;
            MeshQuads.Quad(vh, from, from + fromEdge, to + toEdge, to, tint, clear);
            MeshQuads.Quad(vh, from, from - fromEdge, to - toEdge, to, tint, clear);
        }

        /// <summary>The newest reading, if there is one: the point the eye looks for.</summary>
        void DrawHead(VertexHelper vh)
        {
            int last = count - 1;
            if (shown != count || !Has(last)) return;
            var axis = new Vector2(0.70710678f, 0.70710678f);
            var half = Vector2.one * (thickness * DotRadius);
            MeshQuads.Fade(vh, at[last], axis, half, thickness * DotEdge, edge);
            if (glow > 0f)
            {
                Color light = color;
                light.a *= glow;
                MeshQuads.Glow(vh, at[last], axis, half, thickness * DotReach, light);
            }
            Color bright = Color.Lerp(color, hot, coreMix);
            bright.a = color.a;
            MeshQuads.Box(vh, at[last], axis, half, bright);
        }

        bool Has(int i) { return i >= 0 && i < count && !float.IsNaN(values[i]); }

        /// <summary>Unit normal of the segment from point <paramref name="i"/> to the next.</summary>
        Vector2 Normal(int i)
        {
            Vector2 along = (at[i + 1] - at[i]).normalized;
            return new Vector2(-along.y, along.x);
        }

        /// <summary>
        /// From point <paramref name="i"/> to the line's upper edge. Neighbouring segments share it, so
        /// they neither crack nor overlap. <paramref name="segment"/> is the one being drawn.
        /// </summary>
        Vector2 Joint(int i, int segment)
        {
            float half = thickness * 0.5f;
            Vector2 own = Normal(segment);
            if (!Has(i - 1) || !Has(i + 1)) return own * half;
            Vector2 mean = (Normal(i - 1) + Normal(i)).normalized;
            return mean * (half / Mathf.Max(1f / MiterLimit, Vector2.Dot(mean, own)));
        }

        /// <summary>One segment: its solid core and a fading edge either side.</summary>
        static void Stroke(VertexHelper vh, Vector2 from, Vector2 to, Vector2 fromEdge, Vector2 toEdge, Color solid)
        {
            Color clear = solid;
            clear.a = 0f;
            const float Outer = 1f + FeatherShare * 2f;
            Add(vh, from - fromEdge, from + fromEdge, to + toEdge, to - toEdge, solid);
            MeshQuads.Quad(vh, from + fromEdge, from + fromEdge * Outer, to + toEdge * Outer, to + toEdge, solid, clear);
            MeshQuads.Quad(vh, from - fromEdge, from - fromEdge * Outer, to - toEdge * Outer, to - toEdge, solid, clear);
        }

        static void Add(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            MeshQuads.Quad(vh, a, b, c, d, tint, tint);
        }
    }
}
