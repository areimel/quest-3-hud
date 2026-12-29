using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>Clock text, identical on every device language.</summary>
    public static class ClockFormat
    {
        public static string Time(DateTime local, bool use24Hour)
        {
            return local.ToString(use24Hour ? "HH:mm" : "h:mm", CultureInfo.InvariantCulture);
        }

        public static string AmPm(DateTime local)
        {
            return local.Hour < 12 ? "AM" : "PM";
        }

        public static string Seconds(DateTime local)
        {
            return local.Second.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string Weekday(DateTime local)
        {
            return local.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant();
        }

        public static string Date(DateTime local)
        {
            return local.ToString("d MMM", CultureInfo.InvariantCulture).ToUpperInvariant();
        }

        /// <summary>Session length as h:mm. Hours keep counting past 24; negative spans show 0:00.</summary>
        public static string Duration(TimeSpan span)
        {
            var totalMinutes = span > TimeSpan.Zero ? span.Ticks / TimeSpan.TicksPerMinute : 0L;
            var hours = totalMinutes / 60;
            var minutes = totalMinutes % 60;
            return hours.ToString(CultureInfo.InvariantCulture) + ":" + minutes.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
