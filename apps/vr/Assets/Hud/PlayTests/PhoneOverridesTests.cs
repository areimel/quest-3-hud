using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// What a paired phone changes in the heading strip and the weather. The phone is simulated and the
    /// web requests are faked; the profile is changed in memory and everything is put back afterwards.
    /// </summary>
    public sealed class PhoneOverridesTests
    {
        const string ShotFolder = "Logs/shots";
        const float Timeout = 5f;
        /// <summary>Longer than the phone's grace after a drop.</summary>
        const float GoneTimeout = 8f;
        /// <summary>Long enough for a widget to tick.</summary>
        const float SettleSeconds = 0.5f;
        const string Chosen = "latitude=52.5&longitude=13.4&";
        const string Forecast = @"{""current"":{""temperature_2m"":7.4,""weather_code"":3,""is_day"":0,""wind_speed_10m"":19.5},
""daily"":{""time"":[1798498800],""temperature_2m_max"":[8.0],""temperature_2m_min"":[6.2]},
""hourly"":{""time"":[],""temperature_2m"":[],""weather_code"":[],""precipitation_probability"":[]}}";

        static readonly SectionId[] Strips = { SectionId.TopCenter, SectionId.BottomCenter };

        /// <summary>Stands in for the web: answers at once, or keeps the answer back.</summary>
        sealed class FakeWeb
        {
            public readonly List<string> Urls = new List<string>();
            public bool Hold;
            public Action<string> Pending;

            public void Send(string url, Action<string> done)
            {
                Urls.Add(url);
                if (Hold) Pending = done;
                else done(Forecast);
            }

            public string Last { get { return Urls[Urls.Count - 1]; } }
        }

        HudApp app;
        PhoneSensorService sensors;
        WeatherService weather;
        SimulatedPhoneSource phone;
        FakeWeb web;
        bool useLocation, useNorth;
        float northYaw;
        WeatherSettings own;
        WeatherReport cache;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;

            app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            sensors = app.Services.Get<PhoneSensorService>();
            weather = app.Services.Get<WeatherService>();
            useLocation = app.State.UsePhoneLocation;
            useNorth = app.State.UsePhoneNorth;
            northYaw = app.State.NorthYawDegrees;
            cache = app.State.WeatherCache;
            var settings = app.State.Weather;
            own = Copy(settings, new WeatherSettings());
            Directory.CreateDirectory(ShotFolder);

            // The fake goes in first, so that nothing here ever reaches the web.
            web = new FakeWeb();
            weather.UseRequests(web.Send);
            app.SwitchProfile("workbench");
            app.State.UsePhoneLocation = false;
            app.State.UsePhoneNorth = true;
            phone = new SimulatedPhoneSource();
            sensors.UseSource(phone);
            yield return Until(() => !sensors.IsPresent, "An earlier phone is still there.", GoneTimeout);
        }

        [TearDown]
        public void Restore()
        {
            if (app == null) return;
            sensors.UseSource(PhoneSources.Create(app));    // also forgets an alignment
            app.State.UsePhoneLocation = false;
            weather.Tick(HudTime.Now);    // lets go of the phone's location
            web.Hold = false;
            weather.Refresh();            // nothing is left in flight or failed

            Copy(own, app.State.Weather);
            app.State.WeatherCache = cache;
            app.State.UsePhoneLocation = useLocation;
            app.State.UsePhoneNorth = useNorth;
            app.State.NorthYawDegrees = northYaw;
            app.ResetActiveProfile();
            app.MarkStateDirty();
            weather.UseRequests(null);
        }

        [UnityTest]
        public IEnumerator TheWeatherFollowsThePhone()
        {
            var widget = StartWithChosenPlace();
            phone.Data = At(10.123456, 20.654321);
            app.State.UsePhoneLocation = true;
            phone.Connect();
            yield return Until(() => weather.UsesPhone, "The phone's location was not taken up.");

            StringAssert.Contains("latitude=10.12&longitude=20.65&", web.Last);
            Assert.IsTrue(weather.Report.FromPhone);
            yield return Until(() => Shows(widget, "Phone location"), "The widget does not say where it got it.");
            Assert.AreEqual("Testville", app.State.Weather.PlaceName);
            Assert.AreEqual(52.5, app.State.Weather.Latitude);
            Assert.AreEqual(13.4, app.State.Weather.Longitude);
            HudSmokeTests.Capture(app, ShotFolder + "/weather-phone.png");

            int asked = web.Urls.Count;
            yield return MoveTo(10.128, 20.654321);
            Assert.AreEqual(asked, web.Urls.Count, "A short walk should not ask again.");

            var old = weather.Report;
            web.Hold = true;
            yield return MoveTo(10.2, 20.654321);
            yield return Until(() => web.Urls.Count == asked + 1, "A long move should ask again.");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.AreEqual(asked + 1, web.Urls.Count);
            Assert.AreSame(old, weather.Report, "The old forecast stays until the new one arrives.");

            web.Pending(null);
            web.Hold = false;
            Assert.IsNotNull(weather.LastError);
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.AreEqual(asked + 1, web.Urls.Count, "A retry waits its turn.");
            weather.Tick(new HudTime(DateTimeOffset.Now.AddSeconds(61)));
            Assert.AreEqual(asked + 2, web.Urls.Count, "The failure after a move was not retried.");
            Assert.IsNull(weather.LastError);

            app.State.UsePhoneLocation = false;
            yield return Until(() => !weather.UsesPhone, "The toggle did not let go of the phone.");
            StringAssert.Contains(Chosen, web.Last);
            Assert.IsFalse(weather.Report.FromPhone);
            yield return Until(() => Shows(widget, "Testville"), "The chosen place did not come back.");
        }

        [UnityTest]
        public IEnumerator ForgettingThePhoneBringsTheChosenPlaceBackAtOnce()
        {
            StartWithChosenPlace();
            phone.Data = At(10.123456, 20.654321);
            app.State.UsePhoneLocation = true;
            phone.Connect();
            yield return Until(() => weather.UsesPhone, "The phone's location was not taken up.");

            phone.State = PhoneLinkState.NotPaired;
            yield return Until(() => !weather.UsesPhone, "A forgotten phone still drives the weather.");
            StringAssert.Contains(Chosen, web.Last);
            Assert.IsFalse(weather.Report.FromPhone);
        }

        [UnityTest]
        public IEnumerator APhoneForecastIsDroppedWithoutThePhone()
        {
            StartWithChosenPlace();
            var stale = weather.Report;
            stale.FromPhone = true;
            yield return Until(() => weather.Report != stale, "The phone's old forecast was kept.");
            Assert.IsFalse(weather.Report.FromPhone);
            StringAssert.Contains(Chosen, web.Last);
        }

        [UnityTest]
        public IEnumerator TheStripAlignsToThePhone()
        {
            var widget = Show("heading", SectionId.TopCenter);
            yield return null;
            Assert.IsNull(FindButton(widget, "Align"), "There is no phone to align to.");

            phone.Data = Facing(90.0);
            phone.Connect();
            yield return Until(() => FindButton(widget, "Align") != null, "No Align button with a phone.");
            app.State.UsePhoneNorth = false;
            yield return Until(() => FindButton(widget, "Align") == null, "Align should follow the toggle.");
            app.State.UsePhoneNorth = true;
            yield return Until(() => FindButton(widget, "Align") != null, "Align did not come back.");

            sensors.SetNorthByHand();
            yield return Until(() => Caption(widget) == "North set by hand", "No caption for a north set by hand.");
            yield return Until(() => sensors.Latest.Heading != null, "No heading arrived.");
            FindButton(widget, "Align").onClick.Invoke();
            yield return Until(() => Bearing(widget) == "090\u00B0", "The strip did not turn to the phone's bearing.");
            yield return Until(() => Caption(widget) == "North from phone", "No caption for the phone's north.");

            FindButton(widget, "Set north").onClick.Invoke();
            yield return Until(() => Bearing(widget) == "000\u00B0", "Set north should win.");
            yield return Until(() => Caption(widget) == "North set by hand", "The caption kept the old source.");
        }

        [UnityTest]
        public IEnumerator TheStripFitsEveryTheme()
        {
            foreach (string themeId in app.Themes.Ids)
                foreach (var section in Strips)
                {
                    app.Active.ThemeId = themeId;
                    var widget = Show("heading", section);
                    yield return null;
                    WidgetLayoutCheck.Check(widget, "heading in " + section + ", " + themeId);
                }

            phone.Data = Facing(90.0);
            phone.Connect();
            yield return Until(() => sensors.IsPresent, "The phone did not appear.");
            foreach (string themeId in app.Themes.Ids)
                foreach (var section in Strips)
                {
                    app.Active.ThemeId = themeId;
                    var widget = Show("heading", section);
                    yield return new WaitForSecondsRealtime(SettleSeconds);
                    Assert.IsNotNull(FindButton(widget, "Align"), themeId);
                    Assert.IsNotNull(Caption(widget), themeId);
                    WidgetLayoutCheck.Check(widget, "heading with a phone in " + section + ", " + themeId);
                    if (section == SectionId.TopCenter)
                        HudSmokeTests.Capture(app, ShotFolder + "/heading-phone-" + themeId + ".png");
                }
        }

        // ---- Helpers ---------------------------------------------------------------------

        /// <summary>A weather widget showing a forecast for a chosen place.</summary>
        Transform StartWithChosenPlace()
        {
            var settings = app.State.Weather;
            settings.PlaceName = "Testville";
            settings.Latitude = 52.5;
            settings.Longitude = 13.4;
            settings.HasLocation = true;
            var widget = Show("weather", SectionId.TopRight);
            weather.Refresh();
            Assert.IsNotNull(weather.Report);
            Assert.IsFalse(weather.Report.FromPhone);
            return widget;
        }

        /// <summary>Leaves one widget on the visor and returns it.</summary>
        Transform Show(string widget, SectionId section)
        {
            var group = new WidgetGroup { Id = "g-test", Section = section.ToString() };
            group.Widgets.Add(new WidgetPlacement { Widget = widget });
            app.Active.Groups = new List<WidgetGroup> { group };
            app.Rebuild();
            Assert.AreEqual(1, app.Rig.Section(section).childCount, "No " + widget + " in " + section);
            return app.Rig.Section(section).GetChild(0);
        }

        IEnumerator MoveTo(double lat, double lon)
        {
            phone.Data = At(lat, lon);
            yield return Until(() => sensors.Latest.Location != null && sensors.Latest.Location.Lat == lat,
                "The new position did not arrive.");
            // The weather service ticks before the phone's, so it sees this a frame later.
            yield return null;
            yield return null;
        }

        static IEnumerator Until(Func<bool> done, string what, float seconds = Timeout)
        {
            float giveUp = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < giveUp) yield return null;
            Assert.IsTrue(done(), what);
        }

        /// <summary>A made-up position.</summary>
        static PhoneSnapshot At(double lat, double lon)
        {
            return new PhoneSnapshot { Location = new PhoneLocation { Lat = lat, Lon = lon, AccuracyM = 5 } };
        }

        static PhoneSnapshot Facing(double degrees)
        {
            return new PhoneSnapshot
            {
                Heading = new PhoneHeading { TrueDeg = degrees, Accuracy = PhoneCompassAccuracy.High }
            };
        }

        static WeatherSettings Copy(WeatherSettings from, WeatherSettings to)
        {
            to.PlaceName = from.PlaceName;
            to.Latitude = from.Latitude;
            to.Longitude = from.Longitude;
            to.HasLocation = from.HasLocation;
            to.Unit = from.Unit;
            return to;
        }

        static bool Shows(Transform widget, string text)
        {
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.text == text) return true;
            return false;
        }

        static string LabelText(Transform widget, string name)
        {
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.name == name) return label.text;
            return null;
        }

        static string Bearing(Transform widget) { return LabelText(widget, "Value bearing"); }

        static string Caption(Transform widget) { return LabelText(widget, "Source"); }

        static Button FindButton(Transform widget, string label)
        {
            foreach (var button in widget.GetComponentsInChildren<Button>())
                if (button.name == "Button " + label) return button;
            return null;
        }
    }
}
