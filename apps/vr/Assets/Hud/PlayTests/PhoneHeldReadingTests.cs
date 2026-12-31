using System.Collections;
using Hud.Core;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>Readings that waited in a queue while the headset's main thread stood still.</summary>
    public sealed class PhoneHeldReadingTests
    {
        HudApp app;
        PhoneSensorService service;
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
            locationBefore = app.State.UsePhoneLocation;
            compassBefore = app.State.UsePhoneNorth;
            // Off, or a phone's place could make a real weather request.
            app.State.UsePhoneLocation = false;
            app.State.UsePhoneNorth = true;
        }

        [TearDown]
        public void Restore()
        {
            if (app == null) return;
            service.UseSource(PhoneSources.Create(app));
            app.State.UsePhoneLocation = locationBefore;
            app.State.UsePhoneNorth = compassBefore;
        }

        [UnityTest]
        public IEnumerator AHeadingReceivedBeforeAStallDoesNotSetNorth()
        {
            var phone = new ScriptedPhoneSource();
            service.UseSource(phone);
            long received = HudTime.Now.UtcMs - 4 * PhoneMonitor.StaleAfterMs;

            SendHeadingAndAlign(phone, received);
            yield return null;
            yield return null;

            Assert.IsNull(service.Latest.Heading, "An expired heading is held as current.");
            Assert.AreEqual(NorthSource.None, service.NorthSource, "An expired heading set north.");

            // The same messages just received do set it.
            SendHeadingAndAlign(phone, HudTime.Now.UtcMs);
            yield return null;
            yield return null;
            Assert.AreEqual(NorthSource.Aligned, service.NorthSource);
        }

        static void SendHeadingAndAlign(ScriptedPhoneSource phone, long receivedMs)
        {
            phone.Send(new PhoneMessage
            {
                Data = new PhoneSnapshot { Heading = new PhoneHeading { TrueDeg = 90 } },
                ReceivedMs = receivedMs
            });
            phone.Send(new PhoneMessage { Align = true, ReceivedMs = receivedMs });
        }
    }
}
