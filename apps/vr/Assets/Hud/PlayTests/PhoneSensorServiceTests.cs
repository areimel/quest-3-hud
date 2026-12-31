using System;
using System.Collections;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The phone's readings inside the running app, fed by a simulated phone. The workbench profile
    /// shows nothing that needs the phone; roam has a heading strip and weather.
    /// </summary>
    public sealed class PhoneSensorServiceTests
    {
        const float Timeout = 8f;
        /// <summary>Longer than the once-a-second look at what the HUD needs.</summary>
        const float SettleSeconds = 1.3f;

        HudApp app;
        PhoneSensorService service;
        SimulatedPhoneSource phone;
        string profileBefore;
        float northBefore;
        bool locationBefore, compassBefore;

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
            service = app.Services.Get<PhoneSensorService>();
            Assert.IsNotNull(service);
            profileBefore = app.Active.Id;
            northBefore = app.State.NorthYawDegrees;
            locationBefore = app.State.UsePhoneLocation;
            compassBefore = app.State.UsePhoneNorth;

            // Off, or the weather service would make a real request for the pretend phone's place.
            app.State.UsePhoneLocation = false;
            app.State.UsePhoneNorth = true;
            Show("workbench");
            phone = new SimulatedPhoneSource();
            service.UseSource(phone);
        }

        /// <summary>The app outlives a test, and later ones should not see this one's phone.</summary>
        [TearDown]
        public void Restore()
        {
            if (app == null) return;
            service.UseSource(PhoneSources.Create(app));
            app.ResetActiveProfile();
            app.SwitchProfile(profileBefore);
            app.State.UsePhoneLocation = locationBefore;
            app.State.UsePhoneNorth = compassBefore;
            app.State.NorthYawDegrees = northBefore;
            app.MarkStateDirty();
        }

        [UnityTest]
        public IEnumerator SubscribesToWhatTheWidgetsNeed()
        {
            phone.Connect();
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.AreEqual(0, phone.Subscriptions, "Nothing on the workbench needs the phone.");

            Show("roam");
            yield return Until(() => phone.Subscriptions == 1, "No subscription for the heading strip.");
            CollectionAssert.AreEqual(new[] { PhoneGroups.Location, PhoneGroups.Heading }, phone.Wants.Groups);
            Assert.IsFalse(phone.Wants.Slow);

            Show("workbench");
            yield return Until(() => phone.Subscriptions == 2, "The sensors were not stopped.");
            Assert.AreEqual(0, phone.Wants.Groups.Count);
        }

        [UnityTest]
        public IEnumerator WeatherAloneAsksForASlowLocation()
        {
            // No position, so that nothing is fetched while the toggle is on.
            phone.Data.Location = null;
            app.State.UsePhoneNorth = false;
            app.State.UsePhoneLocation = true;
            Show("roam");
            phone.Connect();
            yield return Until(() => phone.Subscriptions == 1, "No subscription for the weather.");
            CollectionAssert.AreEqual(new[] { PhoneGroups.Location }, phone.Wants.Groups);
            Assert.IsTrue(phone.Wants.Slow);
        }

        [UnityTest]
        public IEnumerator SubscribesAgainAfterAReconnect()
        {
            Show("roam");
            phone.Connect();
            yield return Until(() => phone.Subscriptions == 1, "No subscription.");

            phone.Drop();
            yield return null;
            phone.Connect();
            yield return Until(() => phone.Subscriptions == 2, "The new session was not subscribed.");
            Assert.IsNotNull(phone.Wants);
        }

        [UnityTest]
        public IEnumerator SendsNothingAgainWhenNothingChanged()
        {
            Show("roam");
            phone.Connect();
            yield return Until(() => phone.Subscriptions == 1, "No subscription.");

            app.Rebuild();
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.AreEqual(1, phone.Subscriptions);
        }

        [UnityTest]
        public IEnumerator ReadingsArriveAndGoWhenThePhoneIsForgotten()
        {
            Show("roam");
            phone.Connect();
            yield return Until(() => service.Latest.Heading != null, "No reading arrived.");
            Assert.IsNotNull(service.Latest.Location);
            Assert.IsTrue(service.IsPresent);

            phone.State = PhoneLinkState.NotPaired;
            yield return Until(() => service.Latest.Heading == null && !service.IsPresent,
                "The forgotten phone is still shown.");
            Assert.IsNull(service.Latest.Location);
        }

        [UnityTest]
        public IEnumerator AlignTakesNorthFromThePhone()
        {
            Show("roam");
            phone.Connect();
            yield return Until(() => service.Latest.Heading != null, "No reading arrived.");

            Assert.AreEqual(PhoneAlign.Done, service.Align());
            Assert.AreEqual(NorthSource.Aligned, service.NorthSource);
            float expected = HeadingMath.Normalize360(HeadYaw() - (float)phone.Data.Heading.TrueDeg.Value);
            Assert.AreEqual(0f, Mathf.DeltaAngle(expected, service.NorthYawDegrees), 1f);
        }

        [UnityTest]
        public IEnumerator AlignNeedsAReading()
        {
            phone.Connect();
            yield return null;

            Assert.AreEqual(PhoneAlign.NoReading, service.Align());
            Assert.AreEqual(NorthSource.None, service.NorthSource);

            phone.Data.Heading = null;
            phone.PressAlign();
            yield return null;
            yield return null;
            Assert.AreEqual(NorthSource.None, service.NorthSource);
        }

        [UnityTest]
        public IEnumerator AlignDoesNothingWithPhoneNorthOff()
        {
            app.State.UsePhoneNorth = false;
            phone.Connect();
            phone.PressAlign();
            yield return null;
            yield return null;

            Assert.AreEqual(PhoneAlign.Off, service.Align());
            app.State.UsePhoneNorth = true;
            Assert.AreEqual(NorthSource.None, service.NorthSource, "The phone's button set north.");
        }

        [UnityTest]
        public IEnumerator ThePhonesAlignButtonWorksWithoutAHeadingStrip()
        {
            phone.Connect();
            yield return null;

            phone.PressAlign();
            yield return Until(() => service.NorthSource == NorthSource.Aligned, "North was not set.");
            Assert.AreEqual(0, phone.Subscriptions);
        }

        [UnityTest]
        public IEnumerator NorthSetByHandWinsUntilTheNextAlign()
        {
            phone.Connect();
            phone.PressAlign();
            yield return Until(() => service.NorthSource == NorthSource.Aligned, "North was not set.");

            service.SetNorthByHand();
            Assert.AreEqual(NorthSource.ByHand, service.NorthSource);
            Assert.AreEqual(HeadYaw(), app.State.NorthYawDegrees, 1f);
            Assert.AreEqual(app.State.NorthYawDegrees, service.NorthYawDegrees);

            Assert.AreEqual(PhoneAlign.Done, service.Align());
            Assert.AreEqual(NorthSource.Aligned, service.NorthSource);
        }

        [UnityTest]
        public IEnumerator ForgettingThePhoneForgetsTheNorthItGave()
        {
            phone.Connect();
            phone.PressAlign();
            yield return Until(() => service.NorthSource == NorthSource.Aligned, "North was not set.");

            phone.State = PhoneLinkState.NotPaired;
            yield return Until(() => !service.IsPaired, "The phone was not forgotten.");
            yield return null;

            Assert.AreEqual(NorthSource.None, service.NorthSource, "North still comes from the forgotten phone.");
            Assert.AreEqual(app.State.NorthYawDegrees, service.NorthYawDegrees);
        }

        [UnityTest]
        public IEnumerator AWidgetWithNoRoomOnShowAsksForNothing()
        {
            // A bottom corner is too low for both, so the location widget is left out.
            Arrange(Group(SectionId.TopLeft, "phone"), Group(SectionId.BottomRight, "clock", "location"));
            Assert.AreEqual(1, app.Rig.Section(SectionId.BottomRight).childCount,
                "This test needs the location widget not to fit.");

            phone.Connect();
            yield return Until(() => phone.Subscriptions == 1, "No subscription for the phone widget.");

            CollectionAssert.AreEqual(new[] { PhoneGroups.Battery, PhoneGroups.Signal }, phone.Wants.Groups);
        }

        [UnityTest]
        public IEnumerator TheLocationWidgetDoesNotShowAnHoursOldFixAsCurrent()
        {
            const long ThreeHoursMs = 3 * 60 * 60 * 1000;
            var scripted = new ScriptedPhoneSource();
            service.UseSource(scripted);
            Arrange(Group(SectionId.TopRight, "location"));
            var section = app.Rig.Section(SectionId.TopRight);

            scripted.FixAgeMs = 0;
            yield return Until(() => Text(section, "Value latitude") == PhoneFormat.Latitude(10),
                "A fresh fix is not shown.");

            // The group keeps arriving, so it never goes stale; only the fix gets old.
            scripted.FixAgeMs = ThreeHoursMs;
            yield return new WaitForSecondsRealtime(SettleSeconds);

            Assert.IsNotNull(service.Latest.Location, "The readings should still be arriving.");
            Assert.AreEqual(PhoneFormat.Unknown, Text(section, "Value latitude"));
            Assert.AreEqual(PhoneFormat.Unknown, Text(section, "Value longitude"));
        }

        static WidgetGroup Group(SectionId section, params string[] widgets)
        {
            var group = new WidgetGroup { Id = "g-" + section, Section = section.ToString() };
            foreach (var widget in widgets) group.Widgets.Add(new WidgetPlacement { Widget = widget });
            return group;
        }

        /// <summary>Leaves only these groups on the visor; the tear-down puts the profile back.</summary>
        void Arrange(params WidgetGroup[] groups)
        {
            app.Active.Groups = new List<WidgetGroup>(groups);
            app.Rebuild();
        }

        static string Text(Transform section, string name)
        {
            foreach (var label in section.GetComponentsInChildren<TMP_Text>())
                if (label.name == name) return label.text;
            return null;
        }

        static float HeadYaw() { return HeadPose.Yaw(Camera.main.transform); }

        /// <summary>Shows a profile as it ships.</summary>
        void Show(string id)
        {
            app.SwitchProfile(id);
            app.ResetActiveProfile();
        }

        static IEnumerator Until(Func<bool> done, string failure)
        {
            float giveUp = Time.realtimeSinceStartup + Timeout;
            while (!done() && Time.realtimeSinceStartup < giveUp) yield return null;
            Assert.IsTrue(done(), failure);
        }
    }
}
