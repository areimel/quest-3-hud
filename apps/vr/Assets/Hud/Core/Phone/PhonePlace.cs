using System;

namespace Hud.Core
{
    /// <summary>
    /// The place the weather is fetched for while the phone gives a recent position. Held in memory
    /// only: the synced weather settings are never changed.
    /// </summary>
    public sealed class PhonePlace
    {
        public const double MoveMetres = 2000;
        public const long FreshMs = 30 * 60 * 1000;
        public const string Name = "Phone location";

        private const double WorstAccuracyM = 5000;
        private const double EarthRadiusM = 6371000;
        private const int Decimals = 2;    // about 1 km: the forecast service needs no more

        private double _latitude;
        private double _longitude;
        private long _fixUtcMs;

        public bool InUse { get; private set; }

        /// <summary>True if the place appeared, moved or ended.</summary>
        /// <param name="paired">With no phone paired the place ends at once, however new its fix.</param>
        public bool Update(PhoneLocation fix, long nowMs, bool paired = true)
        {
            if (!paired) return Clear();
            if (IsUsable(fix, nowMs))
            {
                _fixUtcMs = fix.FixUtcMs;
                if (InUse && Metres(_latitude, _longitude, fix.Lat.Value, fix.Lon.Value) <= MoveMetres)
                {
                    return false;
                }

                _latitude = fix.Lat.Value;
                _longitude = fix.Lon.Value;
                InUse = true;
                return true;
            }

            // The clock was set back: count from now.
            if (nowMs < _fixUtcMs) _fixUtcMs = nowMs;
            return nowMs - _fixUtcMs >= FreshMs && Clear();
        }

        /// <summary>True if a place was in use.</summary>
        public bool Clear()
        {
            bool was = InUse;
            InUse = false;
            return was;
        }

        /// <summary><paramref name="own"/> itself when not in use, else a copy naming the phone's place.</summary>
        public WeatherSettings Effective(WeatherSettings own)
        {
            if (!InUse || own == null) return own;
            return new WeatherSettings
            {
                PlaceName = Name,
                Latitude = Math.Round(_latitude, Decimals, MidpointRounding.AwayFromZero),
                Longitude = Math.Round(_longitude, Decimals, MidpointRounding.AwayFromZero),
                HasLocation = true,
                Unit = own.Unit
            };
        }

        private static bool IsUsable(PhoneLocation fix, long nowMs)
        {
            return fix != null && fix.HasPosition
                && (!fix.AccuracyM.HasValue || fix.AccuracyM.Value <= WorstAccuracyM)
                && nowMs - fix.FixUtcMs < FreshMs;
        }

        /// <summary>Great-circle distance (haversine).</summary>
        private static double Metres(double lat1, double lon1, double lat2, double lon2)
        {
            const double toRadians = Math.PI / 180.0;
            double sinLat = Math.Sin((lat2 - lat1) * toRadians / 2);
            double sinLon = Math.Sin((lon2 - lon1) * toRadians / 2);
            double a = sinLat * sinLat
                + Math.Cos(lat1 * toRadians) * Math.Cos(lat2 * toRadians) * sinLon * sinLon;
            return 2 * EarthRadiusM * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
        }
    }
}
