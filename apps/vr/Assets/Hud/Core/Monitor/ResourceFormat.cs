using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>The short text skins draw for a reading.</summary>
    public static class ResourceFormat
    {
        public const string Unknown = "--";

        /// <summary>
        /// The glanceable figure with its unit. Memory and storage give how full they are;
        /// <see cref="Detail"/> has the amounts.
        /// </summary>
        public static string Value(ResourceReading r)
        {
            if (r == null || !r.Value.HasValue)
            {
                return Unknown;
            }

            double value = r.Value.Value;
            switch (r.Unit)
            {
                case ResourceCatalog.Percent:
                    return Whole(value) + "%";
                case ResourceCatalog.Celsius:
                    return Whole(value) + "\u00B0C";
                case ResourceCatalog.Gigabytes:
                    return r.Fraction.HasValue ? Whole(r.Fraction.Value * 100.0) + "%" : Short(value) + " GB";
                case ResourceCatalog.BytesPerSecond:
                    return Rate(value);
                default:
                    return Short(value);
            }
        }

        /// <summary>"5.1 / 7.6 GB" for memory and storage, empty for everything else.</summary>
        public static string Detail(ResourceReading r)
        {
            if (r == null || r.Unit != ResourceCatalog.Gigabytes || !r.Value.HasValue || !r.Max.HasValue)
            {
                return "";
            }

            return Short(r.Value.Value) + " / " + Short(r.Max.Value) + " GB";
        }

        private static string Rate(double bytesPerSecond)
        {
            double kilobytes = Math.Round(bytesPerSecond / 1000.0, MidpointRounding.AwayFromZero);
            return kilobytes < 1000.0
                ? Whole(kilobytes) + " kB/s"
                : Short(bytesPerSecond / 1000000.0) + " MB/s";
        }

        private static string Whole(double value)
        {
            return Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>One decimal below 100, none from there up.</summary>
        private static string Short(double value)
        {
            double tenths = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            return tenths < 100.0 ? tenths.ToString("0.0", CultureInfo.InvariantCulture) : Whole(value);
        }
    }
}
