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
    /// The settings panel's PC page. Nothing is paired and nothing connects: the app's own link is only
    /// looked at, and the paired view runs on a link whose files are in memory.
    /// </summary>
    public sealed class SettingsTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.5f;
        const int PagesBefore = 6;

        sealed class MemoryFiles : ILinkFiles
        {
            public PairingRecord Pairing;

            public bool StateWasLost { get { return false; } }
            public PairingRecord LoadPairing() { return Pairing; }
            public bool SavePairing(PairingRecord record) { Pairing = record; return true; }
            public bool DeletePairing() { Pairing = null; return true; }

            public StoredIndex LoadIndex(out SyncIndex index)
            {
                index = new SyncIndex();
                index.Normalise();
                return StoredIndex.Missing;
            }

            public bool SaveIndex(SyncIndex index) { return true; }
            public Dictionary<string, ScanPictureInfo> LoadLacking() { return null; }
            public bool SaveLacking(Dictionary<string, ScanPictureInfo> lacking) { return true; }
        }

        /// <summary>A PC that never answers.</summary>
        sealed class SilentTransport : ILinkTransport
        {
            public TransportState State { get; private set; }
            public void Connect(Uri uri) { State = TransportState.Connecting; }
            public bool Send(string text) { return false; }
            public void Close(int closeCode) { State = TransportState.Closed; }
            public void Dispose() { State = TransportState.Closed; }

            public bool TryReceive(out TransportEvent next)
            {
                next = null;
                return false;
            }
        }

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator ThePcPageBuildsInEveryTheme()
        {
            var app = Prepare();
            string original = app.Active.ThemeId;
            try
            {
                yield return OpenPage(app);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/settings-pairing.png");

                foreach (string themeId in app.Themes.Ids)
                {
                    app.SetTheme(themeId);
                    yield return null;
                    Assert.IsNotNull(Find(Panel(app), "Button Pair with PC"), themeId);
                    Press(Panel(app), "Button Type a code instead");
                    yield return null;
                    Assert.IsNotNull(Find(Panel(app), "Button Connect"), themeId);
                    Press(Panel(app), "Button Use the camera");
                    yield return null;
                }
            }
            finally
            {
                app.Edit.Exit();
                app.SetTheme(original);
            }
        }

        [UnityTest]
        public IEnumerator PairWithPcEntersPairModeAndCancelComesBack()
        {
            var app = Prepare();
            try
            {
                yield return OpenPage(app);
                Press(Panel(app), "Button Pair with PC");
                yield return null;
                yield return null;

                Assert.AreEqual(VisorModeIds.Pair, app.Modes.Current.Id);
                Assert.IsFalse(app.Edit.IsActive);
                Assert.IsFalse(Panel(app).gameObject.activeSelf, "No settings panel should be left.");
                Assert.AreEqual(0, Panel(app).childCount);

                Press(app.Rig.ToolPanel, "Button Cancel");
                yield return null;
                Assert.AreEqual(VisorModeIds.Standard, app.Modes.Current.Id);
                Assert.IsFalse(app.Edit.IsActive);
                Assert.IsFalse(Panel(app).gameObject.activeSelf);
                Assert.IsNull(app.Rig.ToolPanel.Find("Pair dialog"));
            }
            finally
            {
                app.Edit.Exit();
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator ABadCodeIsExplainedAndNotSent()
        {
            var app = Prepare();
            var page = new PairingSettingsPage(app, () => { });
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Press(holder, "Button Type a code instead");
                Render(app, page, holder);
                Press(holder, "Button Connect");
                Render(app, page, holder);
                Assert.IsTrue(Shows(holder, PairingForm.NeedAddress));

                page.EnterAddress("192.168.1.20");
                page.EnterCode("123");
                page.Connect();
                Render(app, page, holder);
                Assert.IsTrue(Shows(holder, PairingForm.BadCode));
                Assert.IsFalse(Shows(holder, "123"), "The code is never shown.");
                Assert.AreEqual(LinkStatus.Unpaired, app.Link.State);
                Assert.IsNull(app.Link.Status().Message, "The service should not have been asked.");
                yield return null;
            }
            finally
            {
                Ui.Remove(holder);
            }
        }

        [UnityTest]
        public IEnumerator ForgettingThePcTakesTwoPresses()
        {
            var app = Prepare();
            var files = new MemoryFiles
            {
                Pairing = new PairingRecord
                {
                    PcId = "pc_ffeeddccbbaa9988",
                    PcName = "Workshop PC",
                    Addresses = new List<string> { "127.0.0.1" },
                    Port = 1,
                    Secret = LinkProof.Base64Url(LinkProof.RandomBytes(LinkProtocol.DeviceSecretBytes)),
                    DeviceId = "hs_0011223344556677"
                }
            };
            var link = new LinkService(app, app.Services,
                new LinkParts { Files = files, CreateTransport = _ => new SilentTransport() });
            var page = new PairingSettingsPage(app, () => { }, link);
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Assert.IsTrue(Shows(holder, "Connecting to Workshop PC"));
                Press(holder, "Button Forget PC");
                Assert.IsNotNull(files.Pairing, "One press should only arm it.");
                Render(app, page, holder);
                Press(holder, "Button Sure?");
                Assert.IsNull(files.Pairing);
                Assert.AreEqual(LinkStatus.Unpaired, link.State);
                Render(app, page, holder);
                Assert.IsNull(Find(holder, "Button Forget PC"));
                yield return null;
            }
            finally
            {
                Ui.Remove(holder);
                link.Dispose();
            }
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            Assume.That(app.Link.State, Is.EqualTo(LinkStatus.Unpaired), "the developer's own data is paired");
            app.SwitchProfile("workbench");
            app.Modes.Set(VisorModeIds.Standard);
            return app;
        }

        static Transform Panel(HudApp app) { return app.Rig.transform.Find("Visor/Settings"); }

        static IEnumerator OpenPage(HudApp app)
        {
            app.Edit.Enter();
            for (int i = 0; i < PagesBefore; i++)
            {
                yield return null;
                // One picture of every page on the way, so each can be looked at without a headset.
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/settings-page-" + (i + 1) + ".png");
                Press(Panel(app), "Button More");
            }
            yield return null;
            Assert.IsNotNull(Find(Panel(app), "Button Pair with PC"), "The seventh page should be the PC's.");
        }

        /// <summary>Draws a page's rows by themselves, in place of what was there.</summary>
        static void Render(HudApp app, ISettingsPage page, RectTransform holder)
        {
            Ui.Clear(holder);
            var column = app.Ui.Column(holder, 0f);
            var rows = new SettingsRows(app.Ui, column, 80f, 200f, page.Disarm);
            foreach (var row in page.Rows()) row(rows);
        }

        static Button Find(Transform parent, string name)
        {
            foreach (var button in parent.GetComponentsInChildren<Button>())
                if (button.name == name) return button;
            return null;
        }

        static void Press(Transform parent, string name)
        {
            var button = Find(parent, name);
            Assert.IsNotNull(button, "There is no '" + name + "' to press.");
            button.onClick.Invoke();
        }

        static bool Shows(Transform parent, string text)
        {
            foreach (var label in parent.GetComponentsInChildren<TMP_Text>())
                if (label.text.Contains(text)) return true;
            return false;
        }
    }
}
