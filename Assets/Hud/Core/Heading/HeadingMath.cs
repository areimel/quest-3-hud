using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>One tick mark on the compass strip.</summary>
    public readonly struct HeadingTick
    {
        /// <summary>Signed degrees from the strip centre; negative is left.</summary>
        public readonly float OffsetDegrees;

        /// <summary>0..359.</summary>
        public readonly int Bearing;

        /// <summary>Cardinal letters for multiples of 45, otherwise empty.</summary>
        public readonly string Label;

        /// <summary>True for multiples of 45.</summary>
        public readonly bool Major;

        public HeadingTick(float offsetDegrees, int bearing, string label, bool major)
        {
            OffsetDegrees = offsetDegrees;
            Bearing = bearing;
            Label = label;
            Major = major;
        }
    }

    /// <summary>
    /// Compass strip maths. "North" is wherever the wearer set it, because the headset
    /// has no real compass. Yaw increases clockwise seen from above.
    /// </summary>
    public static class HeadingMath
    {
        private const float EdgeTolerance = 0.001f;

        private static readonly string[] Cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>Wraps to [0,360). Non-finite input gives 0.</summary>
        public static float Normalize360(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees))
            {
                return 0f;
            }

            var result = degrees % 360f;
            if (result < 0f)
            {
                // The cast forces float precision, so the check below sees the rounded value.
                result = (float)(result + 360f);
            }

            // A tiny negative input can round up to exactly 360.
            return result >= 360f ? 0f : result;
        }

        /// <summary>Shortest signed difference from one angle to another, in (-180,180].</summary>
        public static float DeltaDegrees(float from, float to)
        {
            var delta = Normalize360(to - from);
            return delta > 180f ? delta - 360f : delta;
        }

        public static float Heading(float headYawDegrees, float northYawDegrees)
        {
            return Normalize360(headYawDegrees - northYawDegrees);
        }

        /// <summary>The nearest of the eight cardinal labels.</summary>
        public static string Cardinal(float heading)
        {
            var index = (int)Math.Floor((Normalize360(heading) + 22.5f) / 45f) % 8;
            return Cardinals[index];
        }

        /// <summary>Three digits and a degree sign, for example 045.</summary>
        public static string FormatBearing(float heading)
        {
            var bearing = (int)Math.Round(Normalize360(heading), MidpointRounding.AwayFromZero) % 360;
            return bearing.ToString("000", CultureInfo.InvariantCulture) + "\u00B0";
        }

        /// <summary>Ticks within the window around the heading, ordered left to right.</summary>
        public static List<HeadingTick> VisibleTicks(float heading, float windowDegrees, int stepDegrees)
        {
            var ticks = new List<HeadingTick>();
            if (stepDegrees <= 0 || !(windowDegrees >= 0f))
            {
                return ticks;
            }

            var halfWindow = windowDegrees / 2f + EdgeTolerance;
            var centre = Normalize360(heading);

            // Visiting each bearing once means a window of 360 or more never repeats a tick.
            for (var bearing = 0; bearing < 360; bearing += stepDegrees)
            {
                var offset = DeltaDegrees(centre, bearing);
                if (Math.Abs(offset) <= halfWindow)
                {
                    var major = bearing % 45 == 0;
                    var label = major ? Cardinals[bearing / 45] : "";
                    ticks.Add(new HeadingTick(offset, bearing, label, major));
                }

                // Guard against overflow for very large steps.
                if (stepDegrees >= 360)
                {
                    break;
                }
            }

            ticks.Sort((a, b) => a.OffsetDegrees.CompareTo(b.OffsetDegrees));
            return ticks;
        }
    }
}
