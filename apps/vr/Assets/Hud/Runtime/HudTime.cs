using System;

namespace Hud
{
    /// <summary>One reading of the clock, shared by everything updated in the same frame.</summary>
    public readonly struct HudTime
    {
        public readonly long UtcMs;
        public readonly DateTime Local;

        public HudTime(DateTimeOffset now)
        {
            UtcMs = now.ToUnixTimeMilliseconds();
            Local = now.LocalDateTime;
        }

        /// <summary>Wall-clock time. All time-based HUD state derives from this, never from frame time.</summary>
        public static HudTime Now { get { return new HudTime(DateTimeOffset.Now); } }
    }
}
