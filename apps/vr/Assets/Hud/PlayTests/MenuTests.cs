using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace Hud.PlayTests
{
    /// <summary>
    /// The thumbstick menus on the real scene, driven through <see cref="RadialMenus.Feed"/>. The app is
    /// switched off while a ring is up, or its own reading of the resting sticks would let go of it.
    /// </summary>
    public sealed class MenuTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 1.6f, ShotView = 45f;
        const int ModeSlots = 5, ScanSlot = 1, ThermalSlot = 3;

        StickMenu leftMenu, rightMenu;
        string profile;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;

            var app = HudApp.Instance;
            leftMenu = app.State.Menus.Left;
            rightMenu = app.State.Menus.Right;
            profile = app.Active.Id;
            app.SwitchProfile("workbench");
            app.Modes.Set(VisorModeIds.Standard);
            app.State.Menus.Left = StickMenu.Modes;
            app.State.Menus.Right = StickMenu.Profiles;
            app.Alerts.Acknowledge();
        }

        [TearDown]
        public void Restore()
        {
            var app = HudApp.Instance;
            // Off shuts an open ring without a pick.
            app.State.Menus.Left = app.State.Menus.Right = StickMenu.Off;
            app.Menus.Feed(true, Vector2.zero);
            app.Menus.Feed(false, Vector2.zero);
            app.State.Menus.Left = leftMenu;
            app.State.Menus.Right = rightMenu;
            app.Edit.Exit();
            app.Modes.Set(VisorModeIds.Standard);
            app.SwitchProfile(profile);
            app.MarkStateDirty();
            app.enabled = true;
        }

        [UnityTest]
        public IEnumerator TheModesRingHoldsFiveSlotsAndPicksScan()
        {
            var app = HudApp.Instance;
            app.enabled = false;
            var picked = new List<string>();
            var subscription = app.Events.Subscribe<MenuPicked>(e => picked.Add(e.Id + " " + e.Changed));
            try
            {
                app.Menus.Feed(true, Towards(ScanSlot, ModeSlots));
                Assert.IsTrue(app.Menus.IsOpen(true));
                Assert.IsFalse(app.Menus.IsOpen(false));
                Assert.AreEqual(ScanSlot, app.Menus.Pointed(true));

                var slots = app.Menus.Slots(true);
                var ids = new List<string>();
                var enabled = new List<bool>();
                foreach (var slot in slots)
                {
                    ids.Add(slot.Id);
                    enabled.Add(slot.Enabled);
                }
                CollectionAssert.AreEqual(new[] { VisorModeIds.Standard, VisorModeIds.Scan, VisorModeIds.Highlight,
                    VisorModeIds.Thermal, VisorModeIds.NightVision }, ids);
                CollectionAssert.AreEqual(new[] { true, true, false, false, false }, enabled);

                // Left again in the same frame, so the real detector gets no time to run.
                app.Menus.Feed(true, Vector2.zero);
                Assert.AreEqual(VisorModeIds.Scan, app.Modes.Current.Id);
                app.Modes.Set(VisorModeIds.Standard);
                Assert.IsFalse(app.Menus.IsOpen(true));
                Assert.AreEqual(-1, app.Menus.Pointed(true));
                Assert.AreEqual(0, app.Menus.Slots(true).Count);
                CollectionAssert.AreEqual(new[] { VisorModeIds.Scan + " True" }, picked);
            }
            finally { subscription.Dispose(); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator LettingGoOnAGreyedSlotChangesNothing()
        {
            var app = HudApp.Instance;
            app.enabled = false;
            var picked = new List<string>();
            var subscription = app.Events.Subscribe<MenuPicked>(e => picked.Add(e.Id + " " + e.Changed));
            try
            {
                app.Menus.Feed(true, Towards(ThermalSlot, ModeSlots));
                app.Menus.Feed(true, Vector2.zero);
                Assert.AreEqual(VisorModeIds.Standard, app.Modes.Current.Id);
                Assert.IsFalse(app.Menus.IsOpen(true));
                CollectionAssert.AreEqual(new[] { VisorModeIds.Thermal + " False" }, picked);
            }
            finally { subscription.Dispose(); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheProfilesRingSwitchesProfileAndAnOpenRingSurvivesIt()
        {
            var app = HudApp.Instance;
            app.enabled = false;
            ShowControllers();
            yield return null;
            ShowControllers();

            app.Menus.Feed(true, Towards(ScanSlot, ModeSlots));
            int count = app.Profiles.Ids.Count, other = OtherProfile(app);
            string wanted = app.Profiles.Ids[other];
            app.Menus.Feed(false, Towards(other, Mathf.Min(count, MenuSlots.MaxSlots)));
            Assert.AreEqual(other, app.Menus.Pointed(false));
            app.Menus.Feed(false, Vector2.zero);

            Assert.AreEqual(wanted, app.Active.Id);
            Assert.IsTrue(app.Menus.IsOpen(true), "The other ring should still be open.");
            Assert.IsTrue(app.Menus.View(true).IsShown);
            Assert.IsNotNull(app.Menus.View(true).Root.GetComponentInChildren<TMPro.TMP_Text>());
            Assert.IsFalse(app.Menus.View(false).IsShown);
        }

        [UnityTest]
        public IEnumerator AMenuThatIsOffNeverOpens()
        {
            var app = HudApp.Instance;
            app.enabled = false;
            app.State.Menus.Left = StickMenu.Off;
            app.Menus.Feed(true, Vector2.up);
            Assert.IsFalse(app.Menus.IsOpen(true));
            Assert.IsFalse(app.Menus.View(true).IsShown);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EditModeShutsTheModesRingOnly()
        {
            var app = HudApp.Instance;
            app.enabled = false;
            app.Menus.Feed(true, Towards(ScanSlot, ModeSlots));
            Assert.IsTrue(app.Menus.IsOpen(true));

            app.Edit.Enter();
            app.Menus.Feed(true, Towards(ScanSlot, ModeSlots));
            Assert.IsFalse(app.Menus.IsOpen(true));
            app.Menus.Feed(true, Vector2.zero);
            Assert.AreEqual(VisorModeIds.Standard, app.Modes.Current.Id, "Shutting is not picking.");

            app.Menus.Feed(false, Vector2.up);
            Assert.IsTrue(app.Menus.IsOpen(false), "Profiles can be picked in edit mode.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Ring_Shots()
        {
            var app = HudApp.Instance;
            // Entrances move things.
            yield return new WaitForSecondsRealtime(SettleSeconds);
            app.enabled = false;
            LogAssert.ignoreFailingMessages = true;
            ShowControllers();
            yield return null;
            ShowControllers();
            Directory.CreateDirectory(ShotFolder);

            app.Menus.Feed(true, Towards(ScanSlot, ModeSlots));
            Assert.IsTrue(app.Menus.View(true).IsShown);
            yield return null;
            HudSmokeTests.Capture(app, ShotFolder + "/radial-modes.png", ShotView);
            app.State.Menus.Left = StickMenu.Off;
            app.Menus.Feed(true, Vector2.zero);
            Assert.IsFalse(app.Menus.View(true).IsShown);

            int other = OtherProfile(app);
            app.Menus.Feed(false, Towards(other, Mathf.Min(app.Profiles.Ids.Count, MenuSlots.MaxSlots)));
            Assert.IsTrue(app.Menus.View(false).IsShown);
            yield return null;
            HudSmokeTests.Capture(app, ShotFolder + "/radial-profiles.png", ShotView);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator TheMenusPageCyclesEachStick()
        {
            var app = HudApp.Instance;
            app.Edit.Enter();
            yield return null;
            // The panel opens on its first page; the menus' is the last, one step back.
            Press(app, "Button Previous");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Directory.CreateDirectory(ShotFolder);
            HudSmokeTests.Capture(app, ShotFolder + "/settings-menus.png");

            // Left is on Modes and right on Profiles, so each has its own button name. The right one is
            // pressed first: it turns to Off, which leaves the left one's name unique.
            Press(app, "Button Profiles");
            Assert.AreEqual(StickMenu.Off, app.State.Menus.Right);
            yield return null;
            Press(app, "Button Modes");
            Assert.AreEqual(StickMenu.Profiles, app.State.Menus.Left);
        }

        // ---- Helpers ----------------------------------------------------------------------

        static Vector2 Towards(int slot, int count)
        {
            float x, y;
            RadialMenuMath.Direction(slot, count, out x, out y);
            return new Vector2(x, y);
        }

        /// <summary>The first profile in the ring that is not the one on show.</summary>
        static int OtherProfile(HudApp app)
        {
            for (int i = 0; i < app.Profiles.Ids.Count; i++)
                if (app.Profiles.Ids[i] != app.Active.Id) return i;
            Assert.Fail("There is only one profile.");
            return 0;
        }

        static void Press(HudApp app, string name)
        {
            var panel = app.Rig.transform.Find("Visor/Settings");
            foreach (var button in panel.GetComponentsInChildren<Button>())
            {
                if (button.name != name) continue;
                button.onClick.Invoke();
                return;
            }
            Assert.Fail("There is no '" + name + "' to press.");
        }

        /// <summary>Switches both controllers on and holds them up in front of the wearer.</summary>
        static void ShowControllers()
        {
            // It would switch the untracked controllers off again.
            var modality = Object.FindAnyObjectByType<XRInputModalityManager>(FindObjectsInactive.Include);
            if (modality != null) modality.enabled = false;

            var rig = HudApp.Instance.Rig.transform;
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int found = 0;
            foreach (var visual in all)
            {
                bool left = visual.name == "Left Controller Visual";
                if (!left && visual.name != "Right Controller Visual") continue;
                found++;
                var controller = visual.parent;
                foreach (var behaviour in controller.GetComponentsInChildren<Behaviour>(true))
                    if (behaviour.GetType().Name == "TrackedPoseDriver") behaviour.enabled = false;
                for (var t = visual; t != null; t = t.parent) t.gameObject.SetActive(true);
                // Held naturally, the handle leaning away; the ring then sits a little below eye level.
                controller.SetPositionAndRotation(
                    rig.position + rig.rotation * new Vector3(left ? -0.1f : 0.1f, -0.2f, 0.4f),
                    rig.rotation * Quaternion.Euler(-60f, 0f, 0f));
            }
            Assert.AreEqual(2, found, "The scene should have both controller visuals.");
        }
    }
}
