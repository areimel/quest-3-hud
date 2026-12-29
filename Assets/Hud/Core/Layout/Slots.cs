using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The eight HUD regions. The centre of the view is deliberately not a slot.</summary>
    public enum SlotId { TopLeft, TopCenter, TopRight, Left, Right, BottomLeft, BottomCenter, BottomRight }

    /// <summary>Slot shapes. A widget declares which of these it can render in.</summary>
    [Flags]
    public enum SlotSize { None = 0, Corner = 1, Edge = 2, Strip = 4, Any = Corner | Edge | Strip }

    /// <summary>Where a slot sits, as angles from the HUD centre line, and how big it is.</summary>
    public sealed class SlotSpec
    {
        public SlotId Id { get; }
        public SlotSize Size { get; }
        /// <summary>Degrees right of centre (negative = left).</summary>
        public float YawDegrees { get; }
        /// <summary>Degrees above the horizon line (negative = below).</summary>
        public float PitchDegrees { get; }
        public float WidthDegrees { get; }
        public float HeightDegrees { get; }

        public SlotSpec(SlotId id, SlotSize size, float yaw, float pitch, float width, float height)
        {
            Id = id; Size = size; YawDegrees = yaw; PitchDegrees = pitch; WidthDegrees = width; HeightDegrees = height;
        }

        /// <summary>Panel width in metres when viewed from <paramref name="distance"/> metres.</summary>
        public float WidthAt(float distance) { return SlotLayout.ArcLength(WidthDegrees, distance); }
        public float HeightAt(float distance) { return SlotLayout.ArcLength(HeightDegrees, distance); }
    }

    /// <summary>
    /// The single definition of where HUD slots are. Everything stays inside the comfortable reading
    /// zone: about +/-30 degrees horizontally and +10 to -30 degrees vertically (PRD section 4).
    /// </summary>
    public static class SlotLayout
    {
        public const float ReferenceDistance = 1f;

        public static readonly IReadOnlyList<SlotSpec> All = new[]
        {
            new SlotSpec(SlotId.TopLeft,      SlotSize.Corner, -21f,   5.5f, 16f,  9f),
            new SlotSpec(SlotId.TopCenter,    SlotSize.Strip,    0f,   7.5f, 24f,  5f),
            new SlotSpec(SlotId.TopRight,     SlotSize.Corner,  21f,   5.5f, 16f,  9f),
            new SlotSpec(SlotId.Left,         SlotSize.Edge,   -24f,  -9.5f, 12f, 17f),
            new SlotSpec(SlotId.Right,        SlotSize.Edge,    24f,  -9.5f, 12f, 17f),
            new SlotSpec(SlotId.BottomLeft,   SlotSize.Corner, -21f, -24.5f, 16f,  9f),
            new SlotSpec(SlotId.BottomCenter, SlotSize.Strip,    0f, -26f,   24f,  6f),
            new SlotSpec(SlotId.BottomRight,  SlotSize.Corner,  21f, -24.5f, 16f,  9f),
        };

        public static SlotSpec Get(SlotId id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return All[i];
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        public static bool Fits(SlotSize supported, SlotId slot) { return (supported & Get(slot).Size) != 0; }

        /// <summary>Flat width that subtends <paramref name="degrees"/> at <paramref name="distance"/>.</summary>
        public static float ArcLength(float degrees, float distance)
        {
            return (float)(2.0 * distance * Math.Tan(degrees * Math.PI / 360.0));
        }

        /// <summary>
        /// Unit direction for a yaw/pitch pair in a right-handed-up frame matching Unity:
        /// x = right, y = up, z = forward.
        /// </summary>
        public static void Direction(float yawDegrees, float pitchDegrees, out float x, out float y, out float z)
        {
            double yaw = yawDegrees * Math.PI / 180.0, pitch = pitchDegrees * Math.PI / 180.0;
            x = (float)(Math.Sin(yaw) * Math.Cos(pitch));
            y = (float)Math.Sin(pitch);
            z = (float)(Math.Cos(yaw) * Math.Cos(pitch));
        }
    }
}
