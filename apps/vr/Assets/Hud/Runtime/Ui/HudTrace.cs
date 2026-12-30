using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A small history graph created by <see cref="Ui.Trace"/>: a line with a faint fill under it, on a
    /// hairline baseline, drawn as one mesh. The newest point is at the right and the width always
    /// stands for <see cref="Capacity"/> points, so a short history does not stretch. A missing point
    /// leaves a gap. <see cref="Graphic.color"/> is the line's colour.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudTrace : MaskableGraphic
    {
        public const int Capacity = ResourceSnapshot.HistorySeconds;

        const float FillAlpha = 0.18f;
        /// <summary>Shares of the line's thickness: the baseline, and the soft edge either side.</summary>
        const float BaselineShare = 0.5f, FeatherShare = 0.5f;
        /// <summary>Longest a joint may reach, in half thicknesses, so that a spike grows no horn.</summary>
        const float MiterLimit = 2f;

        static readonly UIVertex[] Quad = new UIVertex[4];

        readonly float[] values = new float[Capacity];     // NaN is a gap
        readonly Vector2[] at = new Vector2[Capacity];
        int count;
        float thickness = 1f;
        Color baseline = Color.clear;

        internal void Style(float lineThickness, Color baselineColor)
        {
            thickness = lineThickness;
            baseline = baselineColor;
            SetVerticesDirty();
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

            Color under = color;
            under.a *= FillAlpha;
            for (int i = 0; i + 1 < count; i++)
            {
                if (!Has(i) || !Has(i + 1)) continue;
                Add(vh, new Vector2(at[i].x, area.yMin), at[i], at[i + 1], new Vector2(at[i + 1].x, area.yMin), under);
            }

            float line = thickness * BaselineShare;
            Add(vh, new Vector2(area.xMin, area.yMin), new Vector2(area.xMin, area.yMin + line),
                new Vector2(area.xMax, area.yMin + line), new Vector2(area.xMax, area.yMin), baseline);

            for (int i = 0; i < count; i++)
            {
                if (!Has(i)) continue;
                if (Has(i + 1)) Stroke(vh, at[i], at[i + 1], Joint(i, i), Joint(i + 1, i));
                else if (!Has(i - 1))
                {
                    // A lone point between gaps still shows, as a dot.
                    var across = new Vector2(half, 0f);
                    Stroke(vh, at[i] - across, at[i] + across, new Vector2(0f, half), new Vector2(0f, half));
                }
            }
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
        void Stroke(VertexHelper vh, Vector2 from, Vector2 to, Vector2 fromEdge, Vector2 toEdge)
        {
            Color solid = color, clear = color;
            clear.a = 0f;
            const float Outer = 1f + FeatherShare * 2f;
            Add(vh, from - fromEdge, from + fromEdge, to + toEdge, to - toEdge, solid);
            Add(vh, from + fromEdge, from + fromEdge * Outer, to + toEdge * Outer, to + toEdge, solid, clear);
            Add(vh, from - fromEdge, from - fromEdge * Outer, to - toEdge * Outer, to - toEdge, solid, clear);
        }

        static void Add(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            Add(vh, a, b, c, d, tint, tint);
        }

        /// <summary>
        /// Corners in order around the quad, a and d in one colour, b and c in the other. Written as
        /// UGUI writes its own quads, so <see cref="VisorMeshEffect"/> can subdivide them.
        /// </summary>
        static void Add(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color near, Color far)
        {
            Quad[0] = Vertex(a, near);
            Quad[1] = Vertex(b, far);
            Quad[2] = Vertex(c, far);
            Quad[3] = Vertex(d, near);
            vh.AddUIVertexQuad(Quad);
        }

        static UIVertex Vertex(Vector2 position, Color tint)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = position;
            vertex.color = tint;
            return vertex;
        }
    }
}
