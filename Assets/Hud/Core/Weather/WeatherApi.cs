using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>Open-Meteo URLs, response parsing and formatting. Does no network access itself.</summary>
    public static class WeatherApi
    {
        public const long RefreshIntervalMs = 15 * 60 * 1000;

        private const int MaxNextHours = 6;
        private const string ForecastBase = "https://api.open-meteo.com/v1/forecast";
        private const string GeocodingBase = "https://geocoding-api.open-meteo.com/v1/search";

        public static string ForecastUrl(WeatherSettings s)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            var unit = s.Unit == TemperatureUnit.Fahrenheit ? "fahrenheit" : "celsius";
            return ForecastBase
                + "?latitude=" + Coordinate(s.Latitude)
                + "&longitude=" + Coordinate(s.Longitude)
                + "&current=temperature_2m,weather_code,is_day,wind_speed_10m"
                + "&hourly=temperature_2m,weather_code,precipitation_probability"
                + "&daily=temperature_2m_max,temperature_2m_min"
                + "&timezone=auto&timeformat=unixtime&forecast_days=2"
                + "&temperature_unit=" + unit;
        }

        public static string GeocodingUrl(string query, int count = 5)
        {
            var name = Uri.EscapeDataString((query ?? "").Trim());
            var limit = Math.Max(1, Math.Min(100, count));
            return GeocodingBase
                + "?name=" + name
                + "&count=" + limit.ToString(CultureInfo.InvariantCulture)
                + "&language=en&format=json";
        }

        /// <summary>
        /// Parses a forecast response. <paramref name="unit"/> must be the unit that was requested.
        /// Never throws; on failure the report is null and error says why.
        /// </summary>
        public static bool TryParseForecast(string json, TemperatureUnit unit, long nowUtcMs,
            out WeatherReport report, out string error)
        {
            report = null;
            JObject root;
            if (!TryParseRoot(json, out root, out error)) return false;

            try
            {
                var current = root["current"] as JObject;
                if (current == null) return Fail("No current weather in response", out error);

                double temperature, code, isDay, wind;
                if (!TryNumber(current["temperature_2m"], out temperature)
                    || !TryNumber(current["weather_code"], out code)
                    || !TryNumber(current["is_day"], out isDay)
                    || !TryNumber(current["wind_speed_10m"], out wind))
                {
                    return Fail("Current weather is incomplete", out error);
                }

                double high, low;
                if (!TryReadToday(root["daily"] as JObject, nowUtcMs, out high, out low))
                {
                    return Fail("No daily high/low in response", out error);
                }

                List<HourForecast> nextHours;
                if (!TryReadNextHours(root["hourly"] as JObject, nowUtcMs, out nextHours))
                {
                    return Fail("No hourly forecast in response", out error);
                }

                report = new WeatherReport
                {
                    FetchedUtcMs = nowUtcMs,
                    Temperature = temperature,
                    Unit = unit,
                    Code = (int)code,
                    IsDay = isDay != 0,
                    High = high,
                    Low = low,
                    WindSpeed = wind,
                    NextHours = nextHours
                };
                return true;
            }
            catch (Exception)
            {
                return Fail("Unexpected weather data", out error);
            }
        }

        /// <summary>Parses a place search. No matches is a success with an empty list.</summary>
        public static bool TryParseGeocoding(string json, out List<PlaceResult> places, out string error)
        {
            places = new List<PlaceResult>();
            JObject root;
            if (!TryParseRoot(json, out root, out error)) return false;

            try
            {
                // Open-Meteo leaves "results" out entirely when nothing matches.
                var token = root["results"];
                if (token == null || token.Type == JTokenType.Null) return true;

                var results = token as JArray;
                if (results == null) return Fail("Unexpected search data", out error);

                foreach (var item in results)
                {
                    var entry = item as JObject;
                    if (entry == null) continue;

                    var name = Text(entry["name"]);
                    double latitude, longitude;
                    if (name.Length == 0
                        || !TryNumber(entry["latitude"], out latitude)
                        || !TryNumber(entry["longitude"], out longitude))
                    {
                        continue;
                    }

                    places.Add(new PlaceResult
                    {
                        Name = name,
                        Region = Text(entry["admin1"]),
                        Country = Text(entry["country"]),
                        Latitude = latitude,
                        Longitude = longitude
                    });
                }
                return true;
            }
            catch (Exception)
            {
                places.Clear();
                return Fail("Unexpected search data", out error);
            }
        }

        /// <summary>
        /// True when there is no report or it is older than the refresh interval. A report stamped
        /// more than one interval in the future (the clock was set back) also counts as stale.
        /// </summary>
        public static bool IsStale(WeatherReport r, long nowUtcMs)
        {
            if (r == null) return true;
            var age = nowUtcMs - r.FetchedUtcMs;
            return age > RefreshIntervalMs || age < -RefreshIntervalMs;
        }

        public static string FormatTemperature(double value, TemperatureUnit unit)
        {
            var suffix = unit == TemperatureUnit.Fahrenheit ? "\u00B0F" : "\u00B0C";
            if (double.IsNaN(value) || double.IsInfinity(value)) return "--" + suffix;

            var rounded = Math.Round(value, MidpointRounding.AwayFromZero);
            if (rounded == 0) rounded = 0; // replaces negative zero
            return rounded.ToString("0", CultureInfo.InvariantCulture) + suffix;
        }

        public static string FormatAge(long fetchedUtcMs, long nowUtcMs)
        {
            var minutes = (nowUtcMs - fetchedUtcMs) / 60000;
            if (minutes < 1) return "just now";
            if (minutes < 60) return Ago(minutes, "min");
            if (minutes < 24 * 60) return Ago(minutes / 60, "h");
            return Ago(minutes / (24 * 60), "d");
        }

        private static string Ago(long amount, string unit)
        {
            return amount.ToString(CultureInfo.InvariantCulture) + " " + unit + " ago";
        }

        private static string Coordinate(double value)
        {
            return value.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }

        /// <summary>Parses the body and rejects Open-Meteo's {"error":true,"reason":...} form.</summary>
        private static bool TryParseRoot(string json, out JObject root, out string error)
        {
            root = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) return Fail("Empty response", out error);

            try
            {
                root = JObject.Parse(json);
                var flag = root["error"];
                if (flag != null && flag.Type == JTokenType.Boolean && (bool)flag)
                {
                    var reason = Text(root["reason"]);
                    return Fail(reason.Length > 0 ? reason : "Weather service error", out error);
                }
                return true;
            }
            catch (Exception)
            {
                return Fail("Unreadable response", out error);
            }
        }

        // Daily timestamps are local midnight, so today is the last day that has already started.
        private static bool TryReadToday(JObject daily, long nowUtcMs, out double high, out double low)
        {
            high = 0;
            low = 0;
            if (daily == null) return false;

            var times = daily["time"] as JArray;
            var highs = daily["temperature_2m_max"] as JArray;
            var lows = daily["temperature_2m_min"] as JArray;
            if (times == null || highs == null || lows == null) return false;

            var today = 0;
            for (var i = 1; i < times.Count; i++)
            {
                double seconds;
                if (TryNumber(times[i], out seconds) && (long)seconds * 1000 <= nowUtcMs) today = i;
            }

            return today < highs.Count && today < lows.Count
                && TryNumber(highs[today], out high)
                && TryNumber(lows[today], out low);
        }

        // Hours with a null temperature or code are skipped; a null rain chance counts as 0.
        private static bool TryReadNextHours(JObject hourly, long nowUtcMs, out List<HourForecast> hours)
        {
            hours = new List<HourForecast>();
            if (hourly == null) return false;

            var times = hourly["time"] as JArray;
            var temperatures = hourly["temperature_2m"] as JArray;
            var codes = hourly["weather_code"] as JArray;
            var chances = hourly["precipitation_probability"] as JArray;
            if (times == null || temperatures == null || codes == null || chances == null) return false;
            if (temperatures.Count != times.Count || codes.Count != times.Count
                || chances.Count != times.Count)
            {
                return false;
            }

            for (var i = 0; i < times.Count && hours.Count < MaxNextHours; i++)
            {
                double seconds, temperature, code, chance;
                if (!TryNumber(times[i], out seconds)) return false;

                var timeMs = (long)seconds * 1000;
                if (timeMs <= nowUtcMs) continue;
                if (!TryNumber(temperatures[i], out temperature) || !TryNumber(codes[i], out code)) continue;
                if (!TryNumber(chances[i], out chance)) chance = 0;

                hours.Add(new HourForecast
                {
                    TimeUtcMs = timeMs,
                    Temperature = temperature,
                    Code = (int)code,
                    PrecipitationChance = (int)Math.Max(0, Math.Min(100, chance))
                });
            }
            return true;
        }

        private static bool TryNumber(JToken token, out double value)
        {
            value = 0;
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
            {
                return false;
            }
            value = (double)token;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string Text(JToken token)
        {
            return token != null && token.Type == JTokenType.String ? ((string)token).Trim() : "";
        }
    }
}
