using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A scale of ticks as one mesh, straight or around a dial, created by <see cref="Ui.Ruler"/> or
    /// <see cref="Ui.ArcTicks"/>. <see cref="Graphic.color"/> is the ticks' colour; an optional marker
    /// in the live colour shows where a value stands on the scale.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudTicks : MaskableGraphic
    {
        /// <summary>A minor tick's length and opacity as shares of a major one's.</summary>
        const float MinorLength = 0.55f, MinorAlpha = 0.65f;
        /// <summary>Tick length around a dial, as a share of its radius.</summary>
        const float ArcLength = 0.14f;
        const float EdgeWidth = 0.8f, MarkerWeight = 1.8f, MarkerReach = 4f, MarkerGlow = 0.7f;

        bool arc, vertical;
        int divisions = 1, major = 5;
        float sweep, inset, weight = 1f, glow;
        Color live, edge;
        float? mark;

        internal void Style(float tickWeight, Color liveColor, Color edgeColor, float glowStrength)
        {
            weight = Mathf.Max(1f, tickWeight * 0.75f);
            live = liveColor;
            edge = edgeColor;
            glow = glowStrength;
            SetVerticesDirty();
        }

        internal void Line(bool isVertical, int steps, int every)
        {
            arc = false;
            vertical = isVertical;
            Scale(steps, every);
        }

        /// <param name="share">Share of a circle covered, centred on the top.</param>
        /// <param name="inside">How far inside the rectangle's circle the ticks start.</param>
        internal void Arc(float share, float inside, int steps, int every)
        {
            arc = true;
            sweep = share;
            inset = inside;
            Scale(steps, every);
        }

        void Scale(int steps, int every)
        {
            divisions = Mathf.Max(1, steps);
            major = Mathf.Max(1, every);
            SetVerticesDirty();
        }

        /// <summary>Puts the live marker at a share of the scale, 0 to 1; null takes it away.</summary>
        public void Mark(float? at01)
        {
            if (at01.HasValue) at01 = Mathf.Clamp01(at01.Value);
            if (at01 == mark) return;
            mark = at01;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect area = GetPixelAdjustedRect();
            if (area.width <= 0f || area.height <= 0f) return;

            Color minor = color;
            minor.a *= MinorAlpha;
            for (int i = 0; i <= divisions; i++)
            {
                bool big = i % major == 0;
                Draw(vh, area, i / (float)divisions, big ? 1f : MinorLength, weight, big ? color : minor, false);
            }
            if (mark.HasValue) Draw(vh, area, mark.Value, 1f, weight * MarkerWeight, live, true);
        }

        /// <summary>One tick at a share of the scale, its length a share of the full one.</summary>
        void Draw(VertexHelper vh, Rect area, float at, float share, float width, Color tint, bool lit)
        {
            Vector2 centre, axis;
            float length;
            if (arc)
            {
                float radius = Mathf.Min(area.width, area.height) * 0.5f;
                length = radius * ArcLength * share;
                float angle = (90f + 180f * sweep - 360f * sweep * at) * Mathf.Deg2Rad;
                axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                centre = area.center + axis * (radius - inset - length * 0.5f);
            }
            else
            {
                // The end ticks stay inside the rectangle.
                float half = weight * MarkerWeight * 0.5f;
                if (vertical)
                {
                    length = area.width * share;
                    axis = Vector2.right;
                    centre = new Vector2(area.center.x, Mathf.Lerp(area.yMin + half, area.yMax - half, at));
                }
                else
                {
                    length = area.height * share;
                    axis = Vector2.up;
                    centre = new Vector2(Mathf.Lerp(area.xMin + half, area.xMax - half, at), area.yMax - length * 0.5f);
                }
            }

            var size = new Vector2(length * 0.5f, width * 0.5f);
            MeshQuads.Fade(vh, centre, axis, size, EdgeWidth, edge);
            if (lit && glow > 0f)
            {
                Color light = tint;
                light.a *= glow * MarkerGlow;
                MeshQuads.Glow(vh, centre, axis, size, MarkerReach, light);
            }
            MeshQuads.Box(vh, centre, axis, size, tint);
        }
    }
}
