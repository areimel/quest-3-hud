using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The rails etched around the edge of the visor. Top readouts hang from a brow rail, bottom ones
    /// sit on a sill, and side ones stand beside a short upright. Each section in use draws only its own
    /// stretch, fading to nothing, so the lines never close into an outline and an empty section leaves
    /// clear glass. Lines are straight here; the visor shader bows them.
    /// </summary>
    public static class VisorFrame
    {
        /// <summary>
        /// Clears and redraws the rails. <paramref name="frame"/>'s origin must be the visor's centre and
        /// its units those of <see cref="SectionLayout"/>.
        /// </summary>
        public static void Build(Ui ui, RectTransform frame, IReadOnlyList<SectionId> occupied)
        {
            Ui.Clear(frame);
            float gap = ui.Theme.Gap;
            float brow = float.MinValue, sill = float.MaxValue;
            foreach (var spec in SectionLayout.All)
            {
                if (OnBrow(spec.Id)) brow = Mathf.Max(brow, spec.Rect.Top + gap);
                if (OnSill(spec.Id)) sill = Mathf.Min(sill, spec.Rect.Bottom - gap);
            }

            foreach (var spec in SectionLayout.All)
            {
                if (spec.OverlayOnly || !Contains(occupied, spec.Id)) continue;
                if (OnBrow(spec.Id)) DrawLevel(ui, frame, spec, brow, spec.Rect.Top);
                else if (OnSill(spec.Id)) DrawLevel(ui, frame, spec, sill, spec.Rect.Bottom);
                else DrawUpright(ui, frame, spec, gap);
            }
        }

        /// <summary>Whether a section hangs from the rail across the top.</summary>
        public static bool OnBrow(SectionId id)
        {
            return id == SectionId.TopLeft || id == SectionId.TopCenter || id == SectionId.TopRight;
        }

        /// <summary>Whether a section sits on the rail across the bottom.</summary>
        public static bool OnSill(SectionId id)
        {
            return id == SectionId.BottomLeft || id == SectionId.BottomCenter || id == SectionId.BottomRight;
        }

        /// <summary>
        /// One section's stretch of the brow or sill, and the tick joining the two. Ticks are drawn
        /// first so that their dark edges do not cut into the rail.
        /// </summary>
        static void DrawLevel(Ui ui, RectTransform frame, SectionSpec spec, float rail, float sectionEdge)
        {
            var rect = spec.Rect;
            ui.Line(frame, new Vector2(rect.X, rail), new Vector2(rect.X, sectionEdge), LineFade.None);

            if (spec.Form != SlotSize.Corner)
            {
                ui.Line(frame, new Vector2(rect.Left, rail), new Vector2(rect.Right, rail), LineFade.Both);
                return;
            }

            // Corners turn the outer end with a bracket and fade towards the middle of the view.
            bool right = spec.Anchor == SectionAnchor.Right, top = OnBrow(spec.Id);
            float gap = ui.Theme.Gap, size = ui.Theme.RowHeight;
            float outer = right ? rect.Right + gap : rect.Left - gap;
            float inner = right ? rect.Left : rect.Right;
            var bracket = ui.Bracket(frame, top ? (right ? Corner.TopRight : Corner.TopLeft)
                : (right ? Corner.BottomRight : Corner.BottomLeft), size);
            bracket.anchorMin = bracket.anchorMax = frame.pivot;
            bracket.anchoredPosition = new Vector2(outer, rail);
            ui.Line(frame, new Vector2(outer + (right ? -size : size), rail), new Vector2(inner, rail), LineFade.End);
        }

        static void DrawUpright(Ui ui, RectTransform frame, SectionSpec spec, float gap)
        {
            var rect = spec.Rect;
            bool right = spec.Anchor == SectionAnchor.Right;
            float edge = right ? rect.Right : rect.Left;
            float rail = right ? edge + gap : edge - gap;
            ui.Line(frame, new Vector2(rail, rect.Y), new Vector2(edge, rect.Y), LineFade.None);
            ui.Line(frame, new Vector2(rail, rect.Bottom), new Vector2(rail, rect.Top), LineFade.Both);
        }

        static bool Contains(IReadOnlyList<SectionId> ids, SectionId id)
        {
            for (int i = 0; i < ids.Count; i++) if (ids[i] == id) return true;
            return false;
        }
    }
}
