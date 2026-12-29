using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Hud.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    public class WeatherTests
    {
        // Trimmed from a real Open-Meteo response for 52.52, 13.41.
        private const string Forecast = @"{""latitude"":52.512604,""longitude"":13.419517,
""utc_offset_seconds"":3600,""timezone"":""Europe/Berlin"",
""current_units"":{""time"":""unixtime"",""temperature_2m"":""\u00B0C"",""wind_speed_10m"":""km/h""},
""current"":{""time"":1798565400,""interval"":900,""temperature_2m"":7.4,""weather_code"":3,""is_day"":0,""wind_speed_10m"":19.5},
""hourly"":{
""time"":[1798563600,1798567200,1798570800,1798574400,1798578000,1798581600,1798585200,1798588800,1798592400,1798596000],
""temperature_2m"":[7.6,7.3,7.1,7.1,7.0,7.0,6.7,6.5,6.1,6.0],
""weather_code"":[3,3,3,61,61,61,61,3,3,61],
""precipitation_probability"":[3,3,5,5,0,0,3,0,3,20]},
""daily"":{""time"":[1798498800,1798585200],""temperature_2m_max"":[8.0,9.2],""temperature_2m_min"":[6.2,6.0]}}";

        private const string Places = @"{""results"":[
{""id"":2950159,""name"":""Berlin"",""latitude"":52.52437,""longitude"":13.41053,""country"":""Germany"",""admin1"":""State of Berlin""},
{""id"":5083330,""name"":""Berlin"",""latitude"":44.46867,""longitude"":-71.18508,""country"":""United States"",""admin1"":""New Hampshire""}],
""generationtime_ms"":0.107115}";

        private const string NoPlaces = @"{""generationtime_ms"":0.092867}";

        private const string ErrorBody =
            @"{""reason"":""Latitude must be in range of -90 to 90. Given: 999.0."",""error"":true}";

        private const long Now = 1798565400000L;
        private const long Minute = 60000L;

        private static WeatherReport Parse(string json, long now)
        {
            WeatherReport report;
            string error;
            Assert.IsTrue(WeatherApi.TryParseForecast(json, TemperatureUnit.Celsius, now, out report, out error), error);
            Assert.IsNull(error);
            return report;
        }

        private static string ForecastError(string json)
        {
            WeatherReport report;
            string error;
            Assert.IsFalse(WeatherApi.TryParseForecast(json, TemperatureUnit.Celsius, Now, out report, out error));
            Assert.IsNull(report);
            Assert.IsNotEmpty(error);
            return error;
        }

        [Test]
        public void ForecastUrlRequestsEverythingInCelsius()
        {
            var url = WeatherApi.ForecastUrl(new WeatherSettings { Latitude = 52.52, Longitude = -13.41 });

            Assert.That(url, Does.StartWith("https://api.open-meteo.com/v1/forecast?"));
            Assert.That(url, Does.Contain("latitude=52.52&longitude=-13.41"));
            Assert.That(url, Does.Contain("current=temperature_2m,weather_code,is_day,wind_speed_10m"));
            Assert.That(url, Does.Contain("hourly=temperature_2m,weather_code,precipitation_probability"));
            Assert.That(url, Does.Contain("daily=temperature_2m_max,temperature_2m_min"));
            Assert.That(url, Does.Contain("timezone=auto&timeformat=unixtime&forecast_days=2"));
            Assert.That(url, Does.Contain("temperature_unit=celsius"));
        }

        [Test]
        public void ForecastUrlSupportsFahrenheit()
        {
            var url = WeatherApi.ForecastUrl(new WeatherSettings { Unit = TemperatureUnit.Fahrenheit });
            Assert.That(url, Does.Contain("temperature_unit=fahrenheit"));
        }

        [Test]
        public void NumbersIgnoreTheCurrentCulture()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var url = WeatherApi.ForecastUrl(new WeatherSettings { Latitude = 52.52, Longitude = 13.41 });

                Assert.That(url, Does.Contain("latitude=52.52&longitude=13.41"));
                Assert.AreEqual(7.4, Parse(Forecast, Now).Temperature, 1e-9);
                Assert.AreEqual("-4\u00B0C", WeatherApi.FormatTemperature(-3.6, TemperatureUnit.Celsius));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void GeocodingUrlEscapesTheQuery()
        {
            var url = WeatherApi.GeocodingUrl(" S\u00E3o Paulo & co ", 3);

            Assert.That(url, Does.StartWith("https://geocoding-api.open-meteo.com/v1/search?"));
            Assert.That(url, Does.Contain("name=S%C3%A3o%20Paulo%20%26%20co&count=3"));
            Assert.That(WeatherApi.GeocodingUrl("x"), Does.Contain("count=5"));
        }

        [Test]
        public void ParsesARealForecast()
        {
            var report = Parse(Forecast, Now);

            Assert.AreEqual(Now, report.FetchedUtcMs);
            Assert.AreEqual(7.4, report.Temperature, 1e-9);
            Assert.AreEqual(TemperatureUnit.Celsius, report.Unit);
            Assert.AreEqual(3, report.Code);
            Assert.IsFalse(report.IsDay);
            Assert.AreEqual(8.0, report.High, 1e-9);
            Assert.AreEqual(6.2, report.Low, 1e-9);
            Assert.AreEqual(19.5, report.WindSpeed, 1e-9);
        }

        [Test]
        public void NextHoursAreTheSixAfterNow()
        {
            var hours = Parse(Forecast, Now).NextHours;

            Assert.AreEqual(6, hours.Count);
            Assert.AreEqual(1798567200000L, hours[0].TimeUtcMs);
            Assert.AreEqual(1798585200000L, hours[5].TimeUtcMs);
            Assert.AreEqual(7.1, hours[2].Temperature, 1e-9);
            Assert.AreEqual(61, hours[2].Code);
            Assert.AreEqual(5, hours[2].PrecipitationChance);
        }

        [Test]
        public void NextHoursExcludeTheHourExactlyAtNow()
        {
            var hours = Parse(Forecast, 1798567200000L).NextHours;
            Assert.AreEqual(1798570800000L, hours[0].TimeUtcMs);
        }

        [Test]
        public void NextHoursCanRunShortOrEmpty()
        {
            Assert.AreEqual(2, Parse(Forecast, 1798588800000L).NextHours.Count);
            Assert.IsEmpty(Parse(Forecast, 1798596000000L).NextHours);
        }

        [Test]
        public void HighAndLowFollowTheDayContainingNow()
        {
            var report = Parse(Forecast, 1798585200000L);

            Assert.AreEqual(9.2, report.High, 1e-9);
            Assert.AreEqual(6.0, report.Low, 1e-9);
        }

        [Test]
        public void NullHourlyValuesAreTolerated()
        {
            var root = JObject.Parse(Forecast);
            root["hourly"]["temperature_2m"][1] = JValue.CreateNull();
            root["hourly"]["precipitation_probability"][2] = JValue.CreateNull();

            var hours = Parse(root.ToString(), Now).NextHours;

            Assert.AreEqual(1798570800000L, hours[0].TimeUtcMs);
            Assert.AreEqual(0, hours[0].PrecipitationChance);
        }

        [Test]
        public void ErrorBodyReportsTheReason()
        {
            Assert.That(ForecastError(ErrorBody), Does.StartWith("Latitude must be"));

            List<PlaceResult> places;
            string error;
            Assert.IsFalse(WeatherApi.TryParseGeocoding(ErrorBody, out places, out error));
            Assert.That(error, Does.StartWith("Latitude must be"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json")]
        [TestCase("{\"current\":")]
        [TestCase("[1,2]")]
        [TestCase("<html>502</html>")]
        public void MalformedInputFailsWithoutThrowing(string json)
        {
            ForecastError(json);

            List<PlaceResult> places;
            string error;
            Assert.IsFalse(WeatherApi.TryParseGeocoding(json, out places, out error));
            Assert.IsEmpty(places);
            Assert.IsNotEmpty(error);
        }

        [TestCase("current")]
        [TestCase("hourly")]
        [TestCase("daily")]
        public void MissingSectionFails(string section)
        {
            var root = JObject.Parse(Forecast);
            root.Remove(section);
            ForecastError(root.ToString());
        }

        [Test]
        public void MissingOrWronglyTypedFieldFails()
        {
            var missing = JObject.Parse(Forecast);
            ((JObject)missing["current"]).Remove("temperature_2m");
            ForecastError(missing.ToString());

            var wrongType = JObject.Parse(Forecast);
            wrongType["current"]["weather_code"] = "cloudy";
            ForecastError(wrongType.ToString());

            var shortArray = JObject.Parse(Forecast);
            shortArray["hourly"]["weather_code"] = new JArray(3);
            ForecastError(shortArray.ToString());
        }

        [Test]
        public void ParsesGeocodingResults()
        {
            List<PlaceResult> places;
            string error;

            Assert.IsTrue(WeatherApi.TryParseGeocoding(Places, out places, out error), error);
            Assert.AreEqual(2, places.Count);
            Assert.AreEqual("Berlin, State of Berlin, Germany", places[0].DisplayName);
            Assert.AreEqual(44.46867, places[1].Latitude, 1e-9);
            Assert.AreEqual(-71.18508, places[1].Longitude, 1e-9);
        }

        [Test]
        public void GeocodingWithoutResultsIsAnEmptySuccess()
        {
            List<PlaceResult> places;
            string error;

            Assert.IsTrue(WeatherApi.TryParseGeocoding(NoPlaces, out places, out error), error);
            Assert.IsEmpty(places);
            Assert.IsNull(error);
        }

        [Test]
        public void DisplayNameSkipsEmptyParts()
        {
            var place = new PlaceResult { Name = "Monaco", Region = "", Country = "Monaco" };
            Assert.AreEqual("Monaco, Monaco", place.DisplayName);
            Assert.AreEqual("Nowhere", new PlaceResult { Name = "Nowhere" }.DisplayName);
        }

        [Test]
        public void StaleOnlyAfterTheRefreshInterval()
        {
            var report = new WeatherReport { FetchedUtcMs = Now };

            Assert.IsTrue(WeatherApi.IsStale(null, Now));
            Assert.IsFalse(WeatherApi.IsStale(report, Now));
            Assert.IsFalse(WeatherApi.IsStale(report, Now + WeatherApi.RefreshIntervalMs));
            Assert.IsTrue(WeatherApi.IsStale(report, Now + WeatherApi.RefreshIntervalMs + 1));
            Assert.IsTrue(WeatherApi.IsStale(report, Now - WeatherApi.RefreshIntervalMs - 1));
        }

        [TestCase(18.4, "18")]
        [TestCase(18.5, "19")]
        [TestCase(-2.5, "-3")]
        [TestCase(-0.4, "0")]
        [TestCase(-0.0, "0")]
        [TestCase(0.4, "0")]
        public void FormatsRoundedTemperatures(double value, string expected)
        {
            Assert.AreEqual(expected + "\u00B0C", WeatherApi.FormatTemperature(value, TemperatureUnit.Celsius));
            Assert.AreEqual(expected + "\u00B0F", WeatherApi.FormatTemperature(value, TemperatureUnit.Fahrenheit));
        }

        [TestCase(-5 * Minute, "just now")]
        [TestCase(0L, "just now")]
        [TestCase(Minute - 1, "just now")]
        [TestCase(Minute, "1 min ago")]
        [TestCase(59 * Minute, "59 min ago")]
        [TestCase(60 * Minute, "1 h ago")]
        [TestCase(24 * 60 * Minute - 1, "23 h ago")]
        [TestCase(24 * 60 * Minute, "1 d ago")]
        [TestCase(49 * 60 * Minute, "2 d ago")]
        public void FormatsAge(long ageMs, string expected)
        {
            Assert.AreEqual(expected, WeatherApi.FormatAge(Now - ageMs, Now));
        }

        [TestCase("Clear", WeatherIcon.Clear, 0)]
        [TestCase("Mostly clear", WeatherIcon.Clear, 1)]
        [TestCase("Partly cloudy", WeatherIcon.PartlyCloudy, 2)]
        [TestCase("Overcast", WeatherIcon.Cloudy, 3)]
        [TestCase("Fog", WeatherIcon.Fog, 45, 48)]
        [TestCase("Drizzle", WeatherIcon.Drizzle, 51, 53, 55)]
        [TestCase("Icy drizzle", WeatherIcon.Drizzle, 56, 57)]
        [TestCase("Rain", WeatherIcon.Rain, 61, 63)]
        [TestCase("Heavy rain", WeatherIcon.Rain, 65)]
        [TestCase("Freezing rain", WeatherIcon.Rain, 66, 67)]
        [TestCase("Snow", WeatherIcon.Snow, 71, 73)]
        [TestCase("Heavy snow", WeatherIcon.Snow, 75)]
        [TestCase("Snow grains", WeatherIcon.Snow, 77)]
        [TestCase("Showers", WeatherIcon.Showers, 80, 81)]
        [TestCase("Heavy showers", WeatherIcon.Showers, 82)]
        [TestCase("Snow showers", WeatherIcon.Snow, 85, 86)]
        [TestCase("Thunderstorm", WeatherIcon.Thunder, 95, 97)]
        [TestCase("Hail storm", WeatherIcon.Thunder, 96, 99)]
        [TestCase("Unknown", WeatherIcon.Unknown, -1, 4, 100)]
        public void MapsWmoCodes(string text, WeatherIcon icon, params int[] codes)
        {
            foreach (var code in codes)
            {
                Assert.AreEqual(text, WeatherCodes.Describe(code), "code " + code);
                Assert.AreEqual(icon, WeatherCodes.Icon(code, true), "code " + code);
                Assert.LessOrEqual(text.Length, 14);
            }
        }

        [Test]
        public void ClearSkiesHaveANightIcon()
        {
            Assert.AreEqual(WeatherIcon.ClearNight, WeatherCodes.Icon(0, false));
            Assert.AreEqual(WeatherIcon.ClearNight, WeatherCodes.Icon(1, false));
            Assert.AreEqual(WeatherIcon.Rain, WeatherCodes.Icon(61, false));
        }

        [Test]
        public void ReportSurvivesAJsonRoundTrip()
        {
            var original = Parse(Forecast, Now);
            var json = JsonConvert.SerializeObject(original);
            var copy = JsonConvert.DeserializeObject<WeatherReport>(json);

            Assert.AreEqual(6, copy.NextHours.Count);
            Assert.AreEqual(json, JsonConvert.SerializeObject(copy));
            Assert.IsNotNull(JsonConvert.DeserializeObject<WeatherReport>("{\"NextHours\":null}").NextHours);
        }

        [Test]
        public void SettingsSurviveAJsonRoundTrip()
        {
            var original = new WeatherSettings
            {
                PlaceName = "Berlin", Latitude = 52.52, Longitude = 13.41,
                HasLocation = true, Unit = TemperatureUnit.Fahrenheit
            };
            var copy = JsonConvert.DeserializeObject<WeatherSettings>(JsonConvert.SerializeObject(original));

            Assert.AreEqual("Berlin", copy.PlaceName);
            Assert.AreEqual(52.52, copy.Latitude, 1e-9);
            Assert.AreEqual(13.41, copy.Longitude, 1e-9);
            Assert.IsTrue(copy.HasLocation);
            Assert.AreEqual(TemperatureUnit.Fahrenheit, copy.Unit);

            var fresh = new WeatherSettings();
            Assert.AreEqual("", fresh.PlaceName);
            Assert.IsFalse(fresh.HasLocation);
            Assert.AreEqual(TemperatureUnit.Celsius, fresh.Unit);
        }
    }
}
