using System.Collections;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>Pair mode for a phone, and a code of the other kind; the fakes are the PC tests'.</summary>
    public sealed partial class PairModeTests
    {
        const string PhoneCode = "q3hud://pair?v=1&k=phone&a=192.168.1.30&p=47801"
            + "&i=ph_ffeeddccbbaa9988&s=AAECAwQFBgcICQoLDA0ODw&n=Test-phone";

        [UnityTest]
        public IEnumerator APhonesCodeIsRefusedWhenPairingAPc()
        {
            return TheOtherKindIsRefused(PhoneCode, PeerKind.Pc);
        }

        [UnityTest]
        public IEnumerator APcsCodeIsRefusedWhenPairingAPhone()
        {
            return TheOtherKindIsRefused(HudCode, PeerKind.Phone);
        }

        [UnityTest]
        public IEnumerator APhonesCodePairsAPhoneAndTheWordsSaySo()
        {
            var app = Prepare();
            var fakes = new Fakes(PhoneCode);
            var mode = fakes.CreateMode(VisorModeIds.Standard, PeerKind.Phone);
            try
            {
                Assert.AreEqual("Pair with phone", mode.Name);
                app.Modes.Set(mode);
                yield return WaitFor(() => fakes.Paired.Count > 0);
                Assert.AreEqual(PhoneCode, fakes.Paired[0]);

                yield return new WaitForSecondsRealtime(SettleSeconds);
                Assert.IsTrue(OverlayShows(app, "Connecting to your phone"));
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/pair-mode-phone.png");

                fakes.Status = new PairStatus(PairStage.Paired);
                yield return WaitFor(() => app.Modes.Current.Id == VisorModeIds.Standard);
                AssertGone(app, fakes);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator LookingForAPhoneSaysHowCloseToHoldIt()
        {
            var app = Prepare();
            yield return null;
            var overlay = new PairOverlay(app, () => { }, PeerKind.Phone);
            try
            {
                overlay.Draw();
                overlay.Show(PairState.Looking, null);
                Assert.IsTrue(OverlayShows(app, "Look at the code on your phone"));
                Assert.IsTrue(OverlayShows(app, "Hold the phone about 25 cm away"));
            }
            finally
            {
                overlay.Hide();
            }
        }

        static IEnumerator TheOtherKindIsRefused(string code, PeerKind wanted)
        {
            var app = Prepare();
            var fakes = new Fakes(code);
            var mode = fakes.CreateMode(VisorModeIds.Standard, wanted);
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => mode.State == PairState.NotHudCode);
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(PairState.NotHudCode, mode.State);
                Assert.AreEqual(PeerKinds.WrongKind(wanted), mode.Message);
                Assert.AreEqual(0, fakes.Paired.Count);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        static bool OverlayShows(HudApp app, string text)
        {
            Transform overlay = app.Rig.ToolLayer.Find("Pair overlay");
            Assert.IsNotNull(overlay, "Nothing is drawn.");
            foreach (var label in overlay.GetComponentsInChildren<TMP_Text>())
                if (label.text == text) return true;
            return false;
        }
    }
}
