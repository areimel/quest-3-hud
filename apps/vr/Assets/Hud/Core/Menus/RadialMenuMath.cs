using System;

namespace Hud.Core
{
    /// <summary>
    /// Stick to slot. Slot 0 is at the top (y up, x right) and the rest go clockwise in equal wedges.
    /// </summary>
    public static class RadialMenuMath
    {
        /// <summary>A menu opens when the stick reaches this much of full tilt.</summary>
        public const float OpenAt = 0.55f;

        /// <summary>A menu closes when the stick falls below this.</summary>
        public const float CloseAt = 0.30f;

        /// <summary>How far past its edge the pointed slot keeps the stick.</summary>
        public const float HoldDegrees = 8f;

        /// <summary>
        /// Below this tilt an open menu keeps the slot it points at: a stick springing back to the
        /// middle wobbles, and that must not change the pick.
        /// </summary>
        public const float PointAt = 0.45f;

        /// <summary>
        /// The slot the stick points at, or -1 when there are none. <paramref name="previous"/> is kept
        /// while the stick is within <see cref="HoldDegrees"/> of its wedge; -1 when there is none.
        /// </summary>
        public static int SlotAt(float x, float y, int count, int previous)
        {
            if (count <= 0) return -1;

            // Clockwise from up, 0 to 360.
            var angle = Math.Atan2(x, y) * 180.0 / Math.PI;
            if (angle < 0) angle += 360.0;
            var wedge = 360.0 / count;

            if (previous >= 0 && previous < count)
            {
                var off = Math.Abs(angle - previous * wedge);
                if (off > 180.0) off = 360.0 - off;
                if (off <= wedge / 2 + HoldDegrees) return previous;
            }

            return (int)Math.Floor((angle + wedge / 2) / wedge) % count;
        }

        /// <summary>The unit vector to a slot's middle, y up. With no slots it points up.</summary>
        public static void Direction(int index, int count, out float x, out float y)
        {
            var angle = count > 0 ? index * 2.0 * Math.PI / count : 0.0;
            x = (float)Math.Sin(angle);
            y = (float)Math.Cos(angle);
        }
    }
}
