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

namespace Hud.PlayTests
{
    /// <summary>
    /// The three widgets fed by the phone, in every theme and section, with a simulated phone. The
    /// profile and preferences are changed in memory and put back afterwards.
    /// </summary>
    public sealed class PhoneWidgetsTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.6f;
        /// <summary>The simulated phone sends once a second.</summary>
        const float DataSeconds = 5f;
        /// <summary>Longer than the grace after the link drops.</summary>
        const float GoneSeconds = 10f;
        const string Location = "location", Motion = "motion", Phone = "phone";

        static readonly string[] Widgets = { Location, Motion, Phone };
        static readonly SectionId[] Alone =
        {
            SectionId.BottomRight, SectionId.Right, SectionId.Left, SectionId.TopCenter, SectionId.BottomCenter
        };

        HudApp app;
        PhoneSensorService service;
        SimulatedPhoneSource source;
        string theme;
        bool usedPhoneLocation, used24Hour;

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
            usedPhoneLocation = app.State.UsePhoneLocation;
            used24Hour = app.State.Use24Hour;
            // Before any reading arrives: a weather request must never go out.
            app.State.UsePhoneLocation = false;
            app.SwitchProfile("workbench");
            theme = app.Active.ThemeId;
            service = app.Services.Get<PhoneSensorService>();
            source = new SimulatedPhoneSource();
            Directory.CreateDirectory(ShotFolder);
        }

        [TearDown]
        public void Restore()
        {
            if (service == null) return;
            service.UseSource(PhoneSources.Create(app));
            app.State.UsePhoneLocation = usedPhoneLocation;
            app.State.Use24Hour = used24Hour;
            app.MarkStateDirty();
            app.ResetActiveProfile();
            if (app.Active.ThemeId != theme) app.SetTheme(theme);
        }

        [UnityTest]
        public IEnumerator Pictures()
        {
            Connect();
            foreach (string widget in Widgets)
                foreach (var section in SectionsFor(widget))
                {
                    var shown = Arrange(Group(section, widget))[0];
                    yield return Until(() => Arrived(shown), widget + " in " + section);
                    yield return new WaitForSecondsRealtime(SettleSeconds);
                    Shot("phone-" + widget + "-" + section);
                }

            foreach (string themeId in app.Themes.Ids)
            {
                app.Active.ThemeId = themeId;
                var shown = Arrange(Group(SectionId.TopLeft, Phone), Group(SectionId.TopRight, Location),
                    Group(SectionId.BottomRight, Motion));
                yield return Until(() => Array.TrueForAll(shown, Arrived), "all three, " + themeId);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Shot("phone-widgets-" + themeId);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryWidgetFitsEveryThemeAndSection()
        {
            app.State.Use24Hour = false;
            Connect();
            foreach (string themeId in app.Themes.Ids)
            {
                app.Active.ThemeId = themeId;
                SetLongest(120.0);
                // Stacked, which gives each its minimum height.
                yield return Fits(themeId, SectionId.TopRight, Location, Motion);
                yield return Fits(themeId, SectionId.TopRight, Phone, Motion);
                foreach (string widget in Widgets)
                    foreach (var section in Alone) yield return Fits(themeId, section, widget);

                SetLongest(9.9);
                yield return Fits(themeId, SectionId.TopRight, Location, Motion);
                yield return Fits(themeId, SectionId.BottomRight, Motion);
                yield return Fits(themeId, SectionId.TopCenter, Motion);
            }
        }

        [UnityTest]
        public IEnumerator ValuesShowAndMissingOnesAreDashes()
        {
            app.State.Use24Hour = false;
            SetLongest(120.0);
            Connect();
            var shown = Arrange(Group(SectionId.TopLeft, Phone), Group(SectionId.TopRight, Location),
                Group(SectionId.BottomRight, Motion));
            Transform phone = shown[0], location = shown[1], motion = shown[2];
            yield return Until(() => Array.TrueForAll(shown, Arrived), "the first readings");

            Assert.AreEqual(PhoneFormat.Latitude(source.Data.Location.Lat), Text(location, "Value latitude"));
            Assert.AreEqual(PhoneFormat.Longitude(source.Data.Location.Lon), Text(location, "Value longitude"));
            Assert.AreEqual(PhoneFormat.AltitudeLine(source.Data.Location), Text(location, "Value altitude"));
            Assert.AreEqual(PhoneFormat.SpeedKmh(source.Data.Location.SpeedMps), Text(motion, "Value speed"));
            Assert.AreEqual(PhoneFormat.Steps(99999), Text(motion, "Value steps"));
            Assert.AreEqual(PhoneFormat.StepsLine(source.Data.Steps, DateTime.Now, false), Text(motion, "Value since"));
            Assert.AreEqual(PhoneFormat.Percent(100), Text(phone, "Value battery"));
            Assert.AreEqual(PhoneFormat.Signal(source.Data.Signal), Text(phone, "Value signal"));
            Assert.AreEqual("Phone charging", Text(phone, "Caption battery"));

            source.Data.Battery = new PhoneBattery { Percent = 10, Charging = false };
            yield return Until(() => Text(phone, "Caption battery") == "Phone low", "the low battery caption");

            // An empty group says that nothing in it is known.
            source.Data.Location = new PhoneLocation();
            source.Data.Steps = new PhoneSteps();
            source.Data.Battery = new PhoneBattery();
            source.Data.Signal = new PhoneSignal();
            yield return Until(() => Text(phone, "Value battery") == PhoneFormat.Unknown
                && Text(motion, "Value speed") == PhoneFormat.Unknown
                && Text(motion, "Value steps") == PhoneFormat.Unknown
                && Text(location, "Value latitude") == PhoneFormat.Unknown
                && Text(location, "Value longitude") == PhoneFormat.Unknown, "the dashes");
            Assert.AreEqual("Phone battery", Text(phone, "Caption battery"));
        }

        [UnityTest]
        public IEnumerator WithoutAPhoneTheyWaitForOne()
        {
            service.UseSource(source);
            var shown = Arrange(Group(SectionId.TopLeft, Phone), Group(SectionId.TopRight, Location),
                Group(SectionId.BottomRight, Motion));
            // The same widgets throughout: they change by themselves.
            yield return Until(() => Array.TrueForAll(shown, SaysNoPhone), "No phone at the start", GoneSeconds);
            foreach (var widget in shown) WidgetLayoutCheck.Check(widget, "No phone");

            source.Connect();
            yield return Until(() => Array.TrueForAll(shown, Arrived), "the readings after connecting");

            source.Drop();
            yield return new WaitForSecondsRealtime(2f);
            Assert.IsFalse(Array.Exists(shown, SaysNoPhone), "A short drop should not blank the widgets.");
            yield return Until(() => Array.TrueForAll(shown, SaysNoPhone), "No phone after the drop", GoneSeconds);
        }

        void Connect()
        {
            source.Connect();
            service.UseSource(source);
        }

        /// <summary>The longest believable readings, at a made-up place.</summary>
        void SetLongest(double kmh)
        {
            var since = new DateTimeOffset(DateTime.Today.AddHours(14).AddMinutes(5));
            source.Data.Location = new PhoneLocation
            {
                Lat = -89.9999, Lon = -179.9999, AccuracyM = 1500, AltitudeM = 8848,
                SpeedMps = kmh / 3.6, FixMs = HudTime.Now.UtcMs
            };
            source.Data.Steps = new PhoneSteps { Today = 99999, SinceMs = since.ToUnixTimeMilliseconds() };
            source.Data.Battery = new PhoneBattery { Percent = 100, Charging = true };
            source.Data.Signal = new PhoneSignal { Network = PhoneNetwork.Wifi, Bars = 4 };
        }

        /// <summary>Stacks the widgets in one section, waits for the set readings and checks each.</summary>
        IEnumerator Fits(string themeId, SectionId section, params string[] widgets)
        {
            var shown = Arrange(Array.ConvertAll(widgets, widget => Group(section, widget)));
            for (int i = 0; i < shown.Length; i++)
            {
                var widget = shown[i];
                string id = widgets[i], what = id + " in " + section + ", " + themeId;
                yield return Until(() => ShowsData(widget, id), what);
                // Layout groups settle at the end of the frame.
                yield return null;
                WidgetLayoutCheck.Check(widget, what);
            }
        }

        bool ShowsData(Transform widget, string id)
        {
            var data = source.Data;
            if (id == Location)
                return Text(widget, "Value altitude") == PhoneFormat.AltitudeLine(data.Location);
            if (id == Motion)
                return Text(widget, "Value speed") == PhoneFormat.SpeedKmh(data.Location.SpeedMps)
                    && Text(widget, "Value steps") == PhoneFormat.Steps(data.Steps.Today);
            return Text(widget, "Value battery") == PhoneFormat.Percent(data.Battery.Percent);
        }

        /// <summary>The widget's first reading is known.</summary>
        static bool Arrived(Transform widget)
        {
            string value = Text(widget, "Value latitude") ?? Text(widget, "Value coordinates")
                ?? Text(widget, "Value steps") ?? Text(widget, "Value battery");
            return value != null && value != PhoneFormat.Unknown;
        }

        static bool SaysNoPhone(Transform widget)
        {
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.text == "No phone") return true;
            return false;
        }

        static string Text(Transform widget, string name)
        {
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.name == name) return label.text;
            return null;
        }

        static IEnumerable<SectionId> SectionsFor(string widget)
        {
            yield return SectionId.TopRight;
            foreach (var section in Alone) yield return section;
        }

        static WidgetGroup Group(SectionId section, string widget)
        {
            var group = new WidgetGroup { Id = "g-" + section + "-" + widget, Section = section.ToString() };
            group.Widgets.Add(new WidgetPlacement { Widget = widget });
            return group;
        }

        /// <summary>Leaves only these groups on the visor and returns their widgets, in the same order.</summary>
        Transform[] Arrange(params WidgetGroup[] groups)
        {
            app.Active.Groups = new List<WidgetGroup>(groups);
            app.Rebuild();
            var widgets = new Transform[groups.Length];
            var used = new Dictionary<SectionId, int>();
            for (int i = 0; i < groups.Length; i++)
            {
                SectionId section;
                Assert.IsTrue(SectionLayout.TryParse(groups[i].Section, out section));
                int index;
                used.TryGetValue(section, out index);
                used[section] = index + 1;
                Assert.Greater(app.Rig.Section(section).childCount, index, "No room in " + section);
                widgets[i] = app.Rig.Section(section).GetChild(index);
            }
            return widgets;
        }

        static IEnumerator Until(Func<bool> done, string what, float seconds = DataSeconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, end, "Timed out: " + what);
                yield return null;
            }
        }

        void Shot(string name)
        {
            HudSmokeTests.Capture(app, ShotFolder + "/" + name + ".png");
        }
    }
}
