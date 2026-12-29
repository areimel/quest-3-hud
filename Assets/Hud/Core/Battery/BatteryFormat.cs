using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>Battery text and bar maths. Levels run from 0 to 1; negative means unknown.</summary>
    public static class BatteryFormat
    {
        public const float LowThreshold = 0.20f;

        // Absorbs float error, so that 0.2 of 5 segments is 1 segment and not 2.
        private const double SegmentTolerance = 0.00001;

        public static bool IsKnown(float level01)
        {
            // False for NaN as well as for negative values.
            return level01 >= 0f && !float.IsInfinity(level01);
        }

        public static string Percent(float level01)
        {
            if (!IsKnown(level01))
            {
                return "--";
            }

            var percent = (int)Math.Round(Math.Min(level01, 1f) * 100.0, MidpointRounding.AwayFromZero);
            return percent.ToString(CultureInfo.InvariantCulture) + "%";
        }

        public static bool IsLow(float level01, bool charging)
        {
            return IsKnown(level01) && !charging && level01 <= LowThreshold;
        }

        /// <summary>Lit segments out of segmentCount, rounded up so any charge shows one.</summary>
        public static int Segments(float level01, int segmentCount)
        {
            if (!IsKnown(level01) || level01 <= 0f || segmentCount <= 0)
            {
                return 0;
            }

            var exact = (double)Math.Min(level01, 1f) * segmentCount;
            var lit = (int)Math.Ceiling(exact - SegmentTolerance);
            return Math.Max(1, Math.Min(lit, segmentCount));
        }
    }
}
