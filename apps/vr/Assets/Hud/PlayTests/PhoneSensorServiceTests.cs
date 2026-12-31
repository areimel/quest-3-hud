using System;
using System.Collections;
using Hud.Core;
using NUnit.Framework;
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
