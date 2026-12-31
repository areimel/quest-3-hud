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
    /// The settings panel's PC, Phone and Logs pages. Nothing is paired and nothing connects: the app's own
    /// link is only looked at, and the paired views run on a link whose files are in memory.
    /// </summary>
    public sealed class SettingsTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.5f;
        const int PagesBefore = 7;
        const int LogsPagesBefore = 6;
        const int MaxPhoneRows = 6;

        /// <summary>A PC or phone that never answers.</summary>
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
            var files = new MemoryLinkFiles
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
            var page = new PairingSettingsPage(app, () => { }, link.Pc);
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

        [UnityTest]
        public IEnumerator ThePhonePageBuildsInEveryTheme()
        {
            var app = Prepare();
            Assume.That(app.Link.Phone.State, Is.EqualTo(LinkStatus.Unpaired), "the developer's own data is paired");
            string original = app.Active.ThemeId;
            try
            {
                yield return OpenPage(app);
                Press(Panel(app), "Button More");
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/settings-page-9.png");

                foreach (string themeId in app.Themes.Ids)
                {
                    app.SetTheme(themeId);
                    yield return null;
                    Assert.IsNotNull(Find(Panel(app), "Button Pair with phone"), themeId);
                    Assert.IsTrue(Shows(Panel(app), "Phone location"), themeId);
                    Assert.IsTrue(Shows(Panel(app), "Phone north"), themeId);
                    Press(Panel(app), "Button Type a code");
                    yield return null;
                    Assert.IsNotNull(Find(Panel(app), "Button Connect"), themeId);
                    Assert.IsFalse(Shows(Panel(app), "Phone location"), "Typing hides the switches.");
                    Press(Panel(app), "Button Use the camera");
                    yield return null;
                }

                app.SetTheme(original);
                Press(Panel(app), "Button Type a code");
                yield return new WaitForSecondsRealtime(SettleSeconds);
                HudSmokeTests.Capture(app, ShotFolder + "/settings-phone.png");
                Press(Panel(app), "Button Use the camera");
            }
            finally
            {
                app.Edit.Exit();
                app.SetTheme(original);
            }
        }

        [UnityTest]
        public IEnumerator BothPhoneSwitchesFlipAndAreRestored()
        {
            var app = Prepare();
            var state = app.State;
            bool location = state.UsePhoneLocation, north = state.UsePhoneNorth;
            var page = new PhoneSettingsPage(app, () => { });
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Switch(holder, "Phone location").onClick.Invoke();
                Assert.AreEqual(!location, state.UsePhoneLocation);
                Assert.AreEqual(north, state.UsePhoneNorth);
                Render(app, page, holder);
                Switch(holder, "Phone location").onClick.Invoke();
                Assert.AreEqual(location, state.UsePhoneLocation);

                Render(app, page, holder);
                Switch(holder, "Phone north").onClick.Invoke();
                Assert.AreEqual(!north, state.UsePhoneNorth);
                Render(app, page, holder);
                Switch(holder, "Phone north").onClick.Invoke();
                Assert.AreEqual(north, state.UsePhoneNorth);
                yield return null;
            }
            finally
            {
                state.UsePhoneLocation = location;
                state.UsePhoneNorth = north;
                app.MarkStateDirty();
                Ui.Remove(holder);
            }
        }

        [UnityTest]
        public IEnumerator TheEffectsPageSwitchesHaptics()
        {
            var app = Prepare();
            var state = app.State;
            bool haptics = state.HapticsEnabled;
            var page = new EffectsSettingsPage(app);
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                CollectionAssert.Contains(page.Labels, "Haptics");
                Render(app, page, holder);
                Switch(holder, "Haptics").onClick.Invoke();
                Assert.AreEqual(!haptics, state.HapticsEnabled);
                Render(app, page, holder);
                Switch(holder, "Haptics").onClick.Invoke();
                Assert.AreEqual(haptics, state.HapticsEnabled);
                yield return null;
            }
            finally
            {
                state.HapticsEnabled = haptics;
                app.MarkStateDirty();
                Ui.Remove(holder);
            }
        }

        [UnityTest]
        public IEnumerator ForgettingThePhoneTakesTwoPresses()
        {
            var app = Prepare();
            var files = new MemoryLinkFiles { PhonePairing = FakeServer.Phone().Record() };
            var link = new LinkService(app, app.Services,
                new LinkParts { Files = files, CreateTransport = _ => new SilentTransport() });
            var page = new PhoneSettingsPage(app, () => { }, link.Phone);
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Assert.IsTrue(Shows(holder, "Connecting to Pocket phone"));
                Assert.LessOrEqual(page.Rows().Count, MaxPhoneRows);
                Press(holder, "Button Forget phone");
                Assert.IsNotNull(files.PhonePairing, "One press should only arm it.");
                Render(app, page, holder);
                Press(holder, "Button Sure?");
                Assert.IsNull(files.PhonePairing);
                Assert.AreEqual(LinkStatus.Unpaired, link.Phone.State);
                Render(app, page, holder);
                Assert.IsNull(Find(holder, "Button Forget phone"));
                Assert.LessOrEqual(page.Rows().Count, MaxPhoneRows);

                Press(holder, "Button Type a code");
                Assert.IsTrue(page.Pairing.IsTyping);
                Assert.LessOrEqual(page.Rows().Count, MaxPhoneRows);
                page.Pairing.Connect();
                Render(app, page, holder);
                Assert.IsTrue(Shows(holder, PairingForm.NeedAddressFor(PeerKind.Phone)));
                yield return null;
            }
            finally
            {
                Ui.Remove(holder);
                link.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator LogsPage_ShowsTheNewestEntries()
        {
            var app = Prepare();
            try
            {
                foreach (string text in new[] { "oldest line", "middle line", "newest line" }) Warn(text);
                yield return OpenLogs(app);
                // Opening the panel is itself logged, so under "All" events sit above these lines.
                Press(Panel(app), "Button All");
                yield return null;
                Assert.IsNotNull(Find(Panel(app), "Button Warnings"));
                Assert.IsTrue(Shows(Panel(app), "newest line"));
                Assert.IsTrue(Shows(Panel(app), "middle line"));

                Warn("late line");      // the open page redraws by itself
                yield return new WaitForSecondsRealtime(1f);
                Assert.IsTrue(Shows(Panel(app), "late line"));

                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/settings-logs.png");
            }
            finally
            {
                app.Edit.Exit();
            }
        }

        [UnityTest]
        public IEnumerator LogsPage_FilterShowsOnlyErrors()
        {
            var app = Prepare();
            try
            {
                Warn("only a warning");
                LogAssert.Expect(LogType.Error, "[HUD] a real error");
                HudLog.Error("test", "a real error");
                yield return OpenLogs(app);
                Assert.IsTrue(Shows(Panel(app), "only a warning"));

                Press(Panel(app), "Button All");
                yield return null;
                Press(Panel(app), "Button Warnings");
                yield return null;
                Assert.IsNotNull(Find(Panel(app), "Button Errors"));
                Assert.IsTrue(Shows(Panel(app), "a real error"));
                Assert.IsFalse(Shows(Panel(app), "only a warning"));
            }
            finally
            {
                app.Edit.Exit();
            }
        }

        [UnityTest]
        public IEnumerator LogsPage_DetailedToggleSticks()
        {
            var app = Prepare();
            var log = app.Services.Get<HudLogService>();
            bool detailed = log.Detailed;
            var page = new LogsSettingsPage(app, () => { });
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Switch(holder, "Detailed logging").onClick.Invoke();
                Assert.AreEqual(!detailed, log.Detailed);
                Render(app, page, holder);
                Switch(holder, "Detailed logging").onClick.Invoke();
                Assert.AreEqual(detailed, log.Detailed);
                yield return null;
            }
            finally
            {
                log.Detailed = detailed;
                Ui.Remove(holder);
            }
        }

        /// <summary>Only ever presses once: a second press would delete the developer's own session files.</summary>
        [UnityTest]
        public IEnumerator LogsPage_ClearNeedsTwoPresses()
        {
            var app = Prepare();
            var page = new LogsSettingsPage(app, () => { });
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                Render(app, page, holder);
                Press(holder, "Button Clear old sessions");
                Render(app, page, holder);
                Assert.IsNotNull(Find(holder, "Button Sure?"), "One press should only arm it.");
                page.Disarm();
                Render(app, page, holder);
                Assert.IsNull(Find(holder, "Button Sure?"));
                Assert.IsNotNull(Find(holder, "Button Clear old sessions"));
                yield return null;
            }
            finally
            {
                Ui.Remove(holder);
            }
        }

        static void Warn(string text)
        {
            LogAssert.Expect(LogType.Warning, "[HUD] " + text);
            HudLog.Warn("test", text);
        }

        static IEnumerator OpenLogs(HudApp app)
        {
            app.Edit.Enter();
            for (int i = 0; i < LogsPagesBefore; i++)
            {
                yield return null;
                Press(Panel(app), "Button More");
            }
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.IsNotNull(Find(Panel(app), "Button Mark"), "The seventh page should be the log's.");
            // The page keeps its filter while the app lives, and the app outlives a test.
            for (int i = 0; i < 2 && Find(Panel(app), "Button All") == null; i++)
            {
                Press(Panel(app), Find(Panel(app), "Button Warnings") != null ? "Button Warnings" : "Button Errors");
                yield return null;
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
            Assert.IsNotNull(Find(Panel(app), "Button Pair with PC"), "The eighth page should be the PC's.");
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

        /// <summary>The On / Off button on the row with this label.</summary>
        static Button Switch(Transform parent, string label)
        {
            foreach (var text in parent.GetComponentsInChildren<TMP_Text>())
                if (text.text == label) return text.transform.parent.GetComponentInChildren<Button>();
            Assert.Fail("There is no '" + label + "' row.");
            return null;
        }

        static bool Shows(Transform parent, string text)
        {
            foreach (var label in parent.GetComponentsInChildren<TMP_Text>())
                if (label.text.Contains(text)) return true;
            return false;
        }
    }
}
