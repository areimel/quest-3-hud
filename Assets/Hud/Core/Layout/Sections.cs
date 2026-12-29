using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The visor regions. Centre is reserved for tool overlays and emergency alerts.</summary>
    public enum SectionId { TopLeft, TopCenter, TopRight, Left, Right, BottomLeft, BottomCenter, BottomRight, Centre }

    /// <summary>Section shapes. A widget declares which of these it can render in.</summary>
    [Flags]
    public enum SlotSize { None = 0, Corner = 1, Edge = 2, Strip = 4, Any = Corner | Edge | Strip }

    public enum FlowAxis { Vertical, Horizontal }

    /// <summary>The edge a section's content is aligned to.</summary>
    public enum SectionAnchor { Left, Right, Top, Bottom, Centre }

    /// <summary>A rectangle on the flat visor plane: centre and size, in canvas units, +Y up.</summary>
    public struct FlatRect
    {
        public float X, Y, Width, Height;

        public FlatRect(float x, float y, float width, float height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public float Left { get { return X - Width / 2f; } }
        public float Right { get { return X + Width / 2f; } }
        public float Top { get { return Y + Height / 2f; } }
        public float Bottom { get { return Y - Height / 2f; } }
    }

    public sealed class SectionSpec
    {
        public SectionId Id;
        public SlotSize Form;
        public FlatRect Rect;
        public FlowAxis Flow;
        public SectionAnchor Anchor;
        /// <summary>Holds no everyday widgets, so the middle of the view stays clear.</summary>
        public bool OverlayOnly;
    }

    /// <summary>
    /// The single definition of where visor sections are. Each is stated as the angles it subtends
    /// from the eye when the visor is centred on it (radius 1); other radii bend it only slightly.
    /// </summary>
    public static class SectionLayout
    {
        public static readonly IReadOnlyList<SectionSpec> All = new[]
        {
            //   id                      form             yaw   pitch  width height flow                 anchor
            Make(SectionId.TopLeft,      SlotSize.Corner, -17.5f,   3f,   14f, 13f,  FlowAxis.Vertical,   SectionAnchor.Left),
            Make(SectionId.TopCenter,    SlotSize.Strip,    0f,   6.5f, 20f,  6f,  FlowAxis.Horizontal, SectionAnchor.Top),
            Make(SectionId.TopRight,     SlotSize.Corner,  17.5f,   3f,   14f, 13f,  FlowAxis.Vertical,   SectionAnchor.Right),
            Make(SectionId.Left,         SlotSize.Edge,   -19.5f, -13f, 13f, 15f,  FlowAxis.Vertical,   SectionAnchor.Left),
            Make(SectionId.Right,        SlotSize.Edge,    19.5f, -13f, 13f, 15f,  FlowAxis.Vertical,   SectionAnchor.Right),
            Make(SectionId.BottomLeft,   SlotSize.Corner, -17.5f, -25f,   14f,  8f,  FlowAxis.Vertical,   SectionAnchor.Left),
            Make(SectionId.BottomCenter, SlotSize.Strip,    0f, -26.5f, 20f,  6f,  FlowAxis.Horizontal, SectionAnchor.Bottom),
            Make(SectionId.BottomRight,  SlotSize.Corner,  17.5f, -25f,   14f,  8f,  FlowAxis.Vertical,   SectionAnchor.Right),
            Make(SectionId.Centre,       SlotSize.Strip,    0f,  -9f,   20f, 10f,  FlowAxis.Horizontal, SectionAnchor.Centre, true),
        };

        public static SectionSpec Get(SectionId id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return All[i];
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        /// <summary>
        /// Reads a section name from a profile file. Ignores case, spaces, hyphens and underscores,
        /// and rejects numbers, which Enum.TryParse would silently accept.
        /// </summary>
        public static bool TryParse(string name, out SectionId id)
        {
            id = default(SectionId);
            if (name == null) return false;
            string wanted = name.Replace(" ", "").Replace("-", "").Replace("_", "").Trim();
            if (string.Equals(wanted, "Center", StringComparison.OrdinalIgnoreCase))
            {
                id = SectionId.Centre;
                return true;
            }
            foreach (SectionId candidate in Enum.GetValues(typeof(SectionId)))
            {
                if (!string.Equals(wanted, candidate.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
                id = candidate;
                return true;
            }
            return false;
        }

        public static bool Fits(SlotSize supported, SectionId id) { return (supported & Get(id).Form) != 0; }

        /// <summary>Comfort limits as seen from the eye, in degrees; pitch is from the horizon.</summary>
        public const float MaxYawDegrees = 30f, MinPitchDegrees = -32f, MaxPitchDegrees = 12f;

        /// <summary>
        /// The largest size multiplier, about the visor centre, that keeps every section corner within
        /// the comfort limits.
        /// </summary>
        public static float MaxScale(float radius)
        {
            float low = 0f, high = FollowSettings.MaxScale;
            if (IsComfortable(high, radius)) return high;
            for (int i = 0; i < 20; i++)
            {
                float middle = (low + high) / 2f;
                if (IsComfortable(middle, radius)) low = middle; else high = middle;
            }
            return low;
        }

        private static bool IsComfortable(float scale, float radius)
        {
            foreach (var spec in All)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    float u = (corner & 1) == 0 ? spec.Rect.Left : spec.Rect.Right;
                    float v = (corner & 2) == 0 ? spec.Rect.Bottom : spec.Rect.Top;
                    float yaw, pitch;
                    VisorSurface.EyeAngles(u * scale, v * scale, radius, out yaw, out pitch);
                    if (Math.Abs(yaw) > MaxYawDegrees || pitch < MinPitchDegrees || pitch > MaxPitchDegrees) return false;
                }
            }
            return true;
        }

        /// <summary>The smallest rectangle around every section, grown by <paramref name="margin"/> on each side.</summary>
        public static FlatRect Bounds(float margin)
        {
            FlatRect first = All[0].Rect;
            float left = first.Left, right = first.Right, bottom = first.Bottom, top = first.Top;
            foreach (var spec in All)
            {
                left = Math.Min(left, spec.Rect.Left);
                right = Math.Max(right, spec.Rect.Right);
                bottom = Math.Min(bottom, spec.Rect.Bottom);
                top = Math.Max(top, spec.Rect.Top);
            }
            return new FlatRect((left + right) / 2f, (bottom + top) / 2f,
                                right - left + 2f * margin, top - bottom + 2f * margin);
        }

        private static SectionSpec Make(SectionId id, SlotSize form, float yaw, float pitch, float width, float height,
                                        FlowAxis flow, SectionAnchor anchor, bool overlayOnly = false)
        {
            const float Units = VisorSurface.UnitsPerDegree;
            return new SectionSpec
            {
                Id = id,
                Form = form,
                Rect = new FlatRect(yaw * Units, (pitch - VisorSurface.CentreLinePitchDegrees) * Units,
                                    width * Units, height * Units),
                Flow = flow,
                Anchor = anchor,
                OverlayOnly = overlayOnly,
            };
        }
    }

    /// <summary>Shares a section's rectangle between the widgets of a group.</summary>
    public static class SectionFlow
    {
        public const float Gap = 6f;

        /// <summary>Absorbs float rounding so that an exact fit is not refused.</summary>
        private const float Tolerance = 0.01f;

        /// <summary>
        /// One rectangle per minimum size, in the same order, or null when they do not fit; content is
        /// never shrunk. Vertical stacks give each item the full width and its minimum height, starting
        /// at the outer edge (the bottom for bottom sections), except that a lone item fills the
        /// section. Horizontal rows give each item the full height and an equal share of spare width.
        /// </summary>
        public static FlatRect[] Arrange(SectionSpec spec, IReadOnlyList<FlatRect> minSizes)
        {
            int count = minSizes.Count;
            if (count == 0) return new FlatRect[0];

            FlatRect area = spec.Rect;
            bool vertical = spec.Flow == FlowAxis.Vertical;
            float used = Gap * (count - 1);
            for (int i = 0; i < count; i++)
            {
                if (minSizes[i].Width > area.Width + Tolerance) return null;
                if (minSizes[i].Height > area.Height + Tolerance) return null;
                used += vertical ? minSizes[i].Height : minSizes[i].Width;
            }
            float spare = (vertical ? area.Height : area.Width) - used;
            if (spare < -Tolerance) return null;

            var rects = new FlatRect[count];
            if (count == 1)
            {
                rects[0] = area;
                return rects;
            }

            bool upward = spec.Id == SectionId.BottomLeft || spec.Id == SectionId.BottomCenter
                          || spec.Id == SectionId.BottomRight;
            float share = Math.Max(0f, spare) / count;
            float offset = 0f;
            for (int i = 0; i < count; i++)
            {
                if (vertical)
                {
                    float height = minSizes[i].Height;
                    float centre = upward ? area.Bottom + offset + height / 2f : area.Top - offset - height / 2f;
                    rects[i] = new FlatRect(area.X, centre, area.Width, height);
                    offset += height + Gap;
                }
                else
                {
                    float width = minSizes[i].Width + share;
                    rects[i] = new FlatRect(area.Left + offset + width / 2f, area.Y, width, area.Height);
                    offset += width + Gap;
                }
            }
            return rects;
        }
    }
}
