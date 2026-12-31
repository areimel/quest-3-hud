using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>Text for the phone's readings, identical on every device language.</summary>
    public static class PhoneFormat
    {
        public const string Unknown = "--";

        private const double KmhPerMps = 3.6;
        private const long LatestDateMs = 253402300799999;    // the last moment DateTimeOffset holds

        public static string Latitude(double? deg)
        {
            return Coordinate(deg, "N", "S");
        }

        public static string Longitude(double? deg)
        {
            return Coordinate(deg, "E", "W");
        }

        public static string Coordinates(PhoneLocation l)
        {
            if (l == null || !l.HasPosition) return Unknown;
            return Latitude(l.Lat) + ", " + Longitude(l.Lon);
        }

        /// <summary>"Alt 35 m, ±5 m", leaving out an unknown part.</summary>
        public static string AltitudeLine(PhoneLocation l)
        {
            if (l == null) return Unknown;
            string altitude = l.AltitudeM.HasValue ? "Alt " + Whole(l.AltitudeM.Value) + " m" : null;
            string accuracy = null;
            if (l.AccuracyM.HasValue)
            {
                double metres = Math.Round(l.AccuracyM.Value, MidpointRounding.AwayFromZero);
                accuracy = "\u00B1" + (metres < 1000
                    ? Whole(metres) + " m"
                    : (metres / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " km");
            }

            if (altitude == null) return accuracy ?? Unknown;
            return accuracy == null ? altitude : altitude + ", " + accuracy;
        }

        /// <summary>Kilometres per hour, with a decimal below 10.</summary>
        public static string SpeedKmh(double? mps)
        {
            if (!mps.HasValue) return Unknown;
            double kmh = mps.Value * KmhPerMps;
            double tenths = Math.Round(kmh, 1, MidpointRounding.AwayFromZero);
            return tenths < 10 ? tenths.ToString("0.0", CultureInfo.InvariantCulture) : Whole(kmh);
        }

        public static string Steps(long? count)
        {
            return count.HasValue ? count.Value.ToString("N0", CultureInfo.InvariantCulture) : Unknown;
        }

        /// <summary>Says when the count began, unless that was midnight.</summary>
        public static string StepsLine(PhoneSteps s, DateTime localNow, bool use24Hour)
        {
            if (s == null) return Unknown;
            const string today = "Steps today";
            if (!s.SinceMs.HasValue || s.SinceMs.Value > LatestDateMs) return today;

            DateTime since = DateTimeOffset.FromUnixTimeMilliseconds(s.SinceMs.Value).LocalDateTime;
            if (since <= localNow.Date.AddMinutes(1)) return today;

            string time = ClockFormat.Time(since, use24Hour);
            return "Steps since " + (use24Hour ? time : time + " " + ClockFormat.AmPm(since));
        }

        public static string Percent(int? percent)
        {
            return percent.HasValue ? percent.Value.ToString(CultureInfo.InvariantCulture) + "%" : Unknown;
        }

        public static string Signal(PhoneSignal s)
        {
            if (s == null || !s.Network.HasValue) return Unknown;
            if (s.Network.Value == PhoneNetwork.None) return "No signal";

            string name = s.Network.Value == PhoneNetwork.Wifi ? "Wi-Fi"
                : s.Generation == null ? "Cell" : s.Generation.ToUpperInvariant();
            if (!s.Bars.HasValue) return name;
            return name + ", " + s.Bars.Value.ToString(CultureInfo.InvariantCulture) + " of 4 bars";
        }

        private static string Coordinate(double? deg, string positive, string negative)
        {
            if (!deg.HasValue) return Unknown;
            return Math.Abs(deg.Value).ToString("0.0000", CultureInfo.InvariantCulture)
                + "\u00B0 " + (deg.Value < 0 ? negative : positive);
        }

        private static string Whole(double value)
        {
            long whole = (long)Math.Round(value, MidpointRounding.AwayFromZero);
            return whole.ToString(CultureInfo.InvariantCulture);
        }
    }
}
