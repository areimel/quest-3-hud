using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The rails etched around the edge of the visor. A brow sweeps across the top and a sill across the
    /// bottom, each broken between its sections, with an upright on either side. Beside a section in
    /// use the rail is bright and tied to the readout by a tick or a corner bracket; beside an empty one
    /// it is faint. The corners between rails stay open, so the lines never close into an outline.
    /// Lines are straight here; the visor shader bows them.
    /// </summary>
    public static class VisorFrame
    {
        /// <summary>Length of a corner bracket's arms, in list rows.</summary>
        const float BracketRows = 2f;
        /// <summary>How far ticks reach into a section's padding, stopping short of the text.</summary>
        const float TickReach = 0.6f;

        /// <summary>The second line: its distance in rail widths, and its share of the rail's look.</summary>
        const float EchoOffset = 3.5f, EchoStrength = 0.6f, EchoWeight = 0.7f;

        /// <summary>The scale has a mark every degree and a longer one every five. Lengths are in gaps.</summary>
        const float MinorMark = 0.8f, MajorMark = 1.6f, MarkStrength = 0.75f, MarkWeight = 0.75f;
        const int MarksPerMajor = 5;

        /// <summary>
        /// Clears and redraws the rails. <paramref name="frame"/>'s origin must be the visor's centre and
        /// its units those of <see cref="SectionLayout"/>.
        /// </summary>
        public static void Build(Ui ui, RectTransform frame, IReadOnlyList<SectionId> occupied)
        {
            Ui.Clear(frame);
            DrawLevel(ui, frame, occupied, SectionId.TopLeft, SectionId.TopCenter, SectionId.TopRight);
            DrawLevel(ui, frame, occupied, SectionId.BottomLeft, SectionId.BottomCenter, SectionId.BottomRight);

            // Both or neither, so that the visor keeps its shape when only one side is in use.
            bool left = Contains(occupied, SectionId.Left), right = Contains(occupied, SectionId.Right);
            if (!left && !right) return;
            DrawUpright(ui, frame, SectionId.Left, left);
            DrawUpright(ui, frame, SectionId.Right, right);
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

        // ---- Brow and sill ---------------------------------------------------------------

        static void DrawLevel(Ui ui, RectTransform frame, IReadOnlyList<SectionId> occupied,
            SectionId leftId, SectionId middleId, SectionId rightId)
        {
            bool leftUsed = Contains(occupied, leftId), middleUsed = Contains(occupied, middleId);
            bool rightUsed = Contains(occupied, rightId);
            if (!leftUsed && !middleUsed && !rightUsed) return;

            FlatRect left = SectionLayout.Get(leftId).Rect, middle = SectionLayout.Get(middleId).Rect;
            FlatRect right = SectionLayout.Get(rightId).Rect;
            float gap = ui.Theme.Gap;
            bool top = OnBrow(middleId);
            float rail = top ? Mathf.Max(left.Top, middle.Top, right.Top) + gap
                : Mathf.Min(left.Bottom, middle.Bottom, right.Bottom) - gap;

            // The breaks fall between sections, moved sideways by themes that want a lopsided frame.
            float skew = top ? ui.Theme.RailSkew : -ui.Theme.RailSkew, half = ui.Theme.RailBreak * 0.5f;
            float leftBreak = (left.Right + middle.Left) * 0.5f + skew;
            float rightBreak = (middle.Right + right.Left) * 0.5f + skew;

            DrawCorner(ui, frame, top ? Corner.TopLeft : Corner.BottomLeft, left.Left - gap, leftBreak - half, rail, leftUsed);
            DrawCorner(ui, frame, top ? Corner.TopRight : Corner.BottomRight, right.Right + gap, rightBreak + half, rail, rightUsed);

            if (middleUsed)
            {
                float length = gap + Ui.Padding * TickReach;
                ui.FrameLine(frame, new Vector2(middle.X, rail), new Vector2(middle.X, rail + (top ? -length : length)),
                    LineFade.None, 0f);
            }
            DrawSpan(ui, frame, leftBreak + half, rightBreak - half, rail, top, LineFade.Both, Strength(ui, middleUsed));
        }

        /// <summary>An outer stretch. In use it turns the corner with a bracket around the readout.</summary>
        static void DrawCorner(Ui ui, RectTransform frame, Corner which, float outer, float inner, float rail, bool used)
        {
            bool top = which == Corner.TopLeft || which == Corner.TopRight;
            if (!used)
            {
                DrawSpan(ui, frame, outer, inner, rail, top, LineFade.Both, Strength(ui, false));
                return;
            }
            float size = ui.Theme.RowHeight * BracketRows;
            var bracket = ui.Bracket(frame, which, size);
            bracket.anchorMin = bracket.anchorMax = frame.pivot;
            bracket.anchoredPosition = new Vector2(outer, rail);
            DrawSpan(ui, frame, outer + (inner > outer ? size : -size), inner, rail, top, LineFade.End, Strength(ui, true));
        }

        /// <summary>One unbroken stretch of rail with the theme's detail along its outer side.</summary>
        static void DrawSpan(Ui ui, RectTransform frame, float from, float to, float rail, bool top, LineFade fade, float strength)
        {
            float outward = top ? 1f : -1f, taper = ui.Theme.RailTaper;
            // Marks go first, so that their dark edges do not cut into the rail.
            if (ui.Theme.RailDetail == RailDetail.Scale) DrawScale(ui, frame, from, to, rail, outward, strength);
            else if (ui.Theme.RailDetail == RailDetail.Echo)
            {
                float echo = rail + outward * ui.Theme.RailWidth * EchoOffset;
                ui.FrameLine(frame, new Vector2(from, echo), new Vector2(to, echo), fade, taper, strength * EchoStrength, EchoWeight);
            }
            ui.FrameLine(frame, new Vector2(from, rail), new Vector2(to, rail), fade, taper, strength);
        }

        static void DrawScale(Ui ui, RectTransform frame, float from, float to, float rail, float outward, float strength)
        {
            const float Step = VisorSurface.UnitsPerDegree;
            int first = Mathf.CeilToInt(Mathf.Min(from, to) / Step), last = Mathf.FloorToInt(Mathf.Max(from, to) / Step);
            float start = rail + outward * ui.Theme.RailWidth * 0.5f;
            for (int i = first; i <= last; i++)
            {
                float length = ui.Theme.Gap * (i % MarksPerMajor == 0 ? MajorMark : MinorMark);
                ui.FrameLine(frame, new Vector2(i * Step, start), new Vector2(i * Step, start + outward * length),
                    LineFade.None, 0f, strength * MarkStrength, MarkWeight);
            }
        }

        // ---- Sides -----------------------------------------------------------------------

        /// <summary>In use, the upright is capped by a tick at the top, where the readouts start.</summary>
        static void DrawUpright(Ui ui, RectTransform frame, SectionId id, bool used)
        {
            var rect = SectionLayout.Get(id).Rect;
            float inward = id == SectionId.Left ? 1f : -1f;
            float rail = (id == SectionId.Left ? rect.Left : rect.Right) - inward * ui.Theme.Gap;
            if (used)
            {
                float length = ui.Theme.Gap + Ui.Padding * TickReach, half = ui.Theme.RailWidth * 0.5f;
                ui.FrameLine(frame, new Vector2(rail - inward * half, rect.Top - half),
                    new Vector2(rail + inward * length, rect.Top - half), LineFade.None, 0f);
            }
            ui.FrameLine(frame, new Vector2(rail, rect.Top), new Vector2(rail, rect.Bottom),
                used ? LineFade.End : LineFade.Both, ui.Theme.RailTaper, Strength(ui, used));
        }

        static float Strength(Ui ui, bool used) { return used ? 1f : ui.Theme.RailIdle; }

        static bool Contains(IReadOnlyList<SectionId> ids, SectionId id)
        {
            for (int i = 0; i < ids.Count; i++) if (ids[i] == id) return true;
            return false;
        }
    }
}
