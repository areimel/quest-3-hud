using System.Collections.Generic;

namespace Hud.Core
{
    public enum TemperatureUnit { Celsius, Fahrenheit }

    /// <summary>Weather preferences, persisted and shared by all profiles.</summary>
    public sealed class WeatherSettings
    {
        public string PlaceName { get; set; } = "";
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        /// <summary>False until the wearer picks a place.</summary>
        public bool HasLocation { get; set; }
        public TemperatureUnit Unit { get; set; } = TemperatureUnit.Celsius;
    }

    public sealed class HourForecast
    {
        public long TimeUtcMs { get; set; }
        public double Temperature { get; set; }
        public int Code { get; set; }
        /// <summary>Percent, 0 to 100.</summary>
        public int PrecipitationChance { get; set; }
    }

    /// <summary>One fetched forecast, persisted as the offline cache.</summary>
    public sealed class WeatherReport
    {
        private List<HourForecast> _nextHours = new List<HourForecast>();

        public long FetchedUtcMs { get; set; }
        /// <summary>In <see cref="Unit"/>.</summary>
        public double Temperature { get; set; }
        public TemperatureUnit Unit { get; set; }
        /// <summary>WMO weather code.</summary>
        public int Code { get; set; }
        public bool IsDay { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        /// <summary>Kilometres per hour.</summary>
        public double WindSpeed { get; set; }
        /// <summary>Fetched for the paired phone's location. The coordinates themselves are not kept.</summary>
        public bool FromPhone { get; set; }

        /// <summary>Up to 6 hours after the fetch time, in order. Never null.</summary>
        public List<HourForecast> NextHours
        {
            get { return _nextHours; }
            set { _nextHours = value ?? new List<HourForecast>(); }
        }
    }

    /// <summary>A geocoding search hit.</summary>
    public sealed class PlaceResult
    {
        public string Name { get; set; }
        public string Region { get; set; }
        public string Country { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        /// <summary>"Name, Region, Country", skipping empty parts.</summary>
        public string DisplayName
        {
            get
            {
                var parts = new List<string>(3);
                foreach (var part in new[] { Name, Region, Country })
                {
                    if (!string.IsNullOrWhiteSpace(part)) parts.Add(part.Trim());
                }
                return string.Join(", ", parts);
            }
        }
    }
}
