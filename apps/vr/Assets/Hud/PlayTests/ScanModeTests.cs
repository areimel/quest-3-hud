using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hud.PlayTests
{
    /// <summary>
    /// Runs the visor modes in the real scene, with a fake camera and detector for Scan. The HUD
    /// survives scene loads, so every test ends in Standard mode.
    /// </summary>
    public sealed class ScanModeTests
    {
        const string ShotFolder = "Logs/shots";
        /// <summary>Long enough to lock on, and well short of a full scan.</summary>
        const float ShortWait = 0.5f;
        /// <summary>Longer than any theme's entrance.</summary>
        const float SettleSeconds = 1.6f;
        /// <summary>Longer than the least time between two pulses.</summary>
        const float PulseGap = 1.2f;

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
        public IEnumerator SwitchingModesLeavesNothingBehind()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            try
            {
                app.Modes.Set(fakes.CreateMode());
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.Greater(app.Rig.ToolLayer.childCount, 0, "The scan overlay should be drawn.");
                Assert.IsTrue(fakes.Feed.Running);

                app.Modes.Set(VisorModeIds.Standard);
                yield return null;
                Assert.AreEqual(0, app.Rig.ToolLayer.childCount);
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
                Assert.IsFalse(fakes.Feed.Running, "Leaving the mode should stop the camera.");
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [Test]
        public void NextCyclesTheModes()
        {
            var app = Prepare();
            try
            {
                app.Modes.Set(VisorModeIds.Standard);
                app.Modes.Next();
                Assert.AreEqual(VisorModeIds.Scan, app.Modes.Current.Id);
                app.Modes.Next();
                Assert.AreEqual(VisorModeIds.Standard, app.Modes.Current.Id);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator EditModeAndAlertsSuspendTheScan()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            int alert = 0;
            try
            {
                app.Modes.Set(fakes.CreateMode());
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.IsTrue(fakes.Feed.Running);

                app.Edit.Enter();
                yield return Frames(2);
                AssertSuspended(app, fakes);
                app.Edit.Exit();
                yield return Frames(2);
                AssertRunning(app, fakes);

                alert = app.Alerts.Alert("Timer", "Time's up");
                yield return Frames(2);
                Assert.IsTrue(app.Alerts.IsAlerting);
                AssertSuspended(app, fakes);
                app.Alerts.Acknowledge();
                yield return Frames(2);
                AssertRunning(app, fakes);
            }
            finally
            {
                app.Edit.Exit();
                app.Alerts.Withdraw(alert);
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator HoldingTheTriggerScansTheLockedObject()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var mode = fakes.CreateMode();
            GameObject backdrop = null;
            try
            {
                app.Modes.Set(mode);
                backdrop = fakes.CreateBackdrop(app);
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(ScanPhase.Locked, mode.Phase);
                // Let the profile and mode notices and the bracket settle before the picture.
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/scan-lock.png");

                fakes.TriggerHeld = true;
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(ScanPhase.Scanning, mode.Phase);
                fakes.TriggerHeld = false;
                yield return Frames(2);
                Assert.AreEqual(ScanPhase.Locked, mode.Phase, "Letting go should cancel the scan.");
                Assert.IsNull(mode.Result);

                fakes.TriggerHeld = true;
                yield return new WaitForSecondsRealtime(2f);
                Assert.IsNotNull(mode.Result, "A full hold should finish the scan.");
                Assert.AreEqual("cup", mode.Result.Label);
                Assert.Greater(app.Rig.ToolPanel.childCount, 0, "The readout should be showing.");
                fakes.TriggerHeld = false;
                yield return new WaitForSecondsRealtime(SettleSeconds);
                HudSmokeTests.Capture(app, ShotFolder + "/scan-readout.png");

                mode.Save();
                mode.Save();
                Assert.AreEqual(1, fakes.SaveCount, "A scan should be saved once.");

                mode.Dismiss();
                yield return null;
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
                Assert.IsNull(mode.Result);
            }
            finally
            {
                if (backdrop != null) Object.Destroy(backdrop);
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator AThemeChangeRedrawsTheScan()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var mode = fakes.CreateMode();
            try
            {
                app.Modes.Set(mode);
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(ScanPhase.Locked, mode.Phase);

                app.Rebuild();
                yield return Frames(2);
                Assert.Greater(app.Rig.ToolLayer.childCount, 0, "The overlay should be redrawn.");
                Assert.AreEqual(ScanPhase.Locked, mode.Phase);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator Lock_PublishesAcquiredThenSwitchedThenLost_InOrder()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var seen = new List<string>();
            var subscription = app.Events.Subscribe<ScanLockChanged>(
                e => seen.Add(e.Change + " " + e.Reason + " " + e.Label));
            try
            {
                app.Modes.Set(fakes.CreateMode());
                yield return new WaitForSecondsRealtime(ShortWait);

                // The same box, now taken for another class.
                var box = fakes.Detector.Boxes[0];
                box.ClassId = 1;
                fakes.Detector.Boxes[0] = box;
                yield return new WaitForSecondsRealtime(ShortWait);

                fakes.Detector.Boxes.Clear();
                // Longer than the lock's grace period.
                yield return new WaitForSecondsRealtime(1f);

                CollectionAssert.AreEqual(new[]
                {
                    "Acquired None cup",
                    "Switched ClassChanged book",
                    "Lost GraceExpired book"
                }, seen);
            }
            finally
            {
                subscription.Dispose();
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator NewLock_StillKicks()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var cup = fakes.Detector.Boxes[0];
            fakes.Detector.Boxes.Clear();
            var kicks = new List<float>();
            Action<float> kicked = kicks.Add;
            bool effects = app.State.EffectsEnabled;
            try
            {
                app.State.EffectsEnabled = true;
                app.Rebuild();
                app.Modes.Set(fakes.CreateMode());
                // Past the minimum gap after any earlier pulse.
                yield return new WaitForSecondsRealtime(PulseGap);
                VisorEffects.Kicked += kicked;

                fakes.Detector.Boxes.Add(cup);
                yield return new WaitForSecondsRealtime(PulseGap);
                CollectionAssert.AreEqual(new[] { 0.5f }, kicks, "One pulse for the new lock, and no more while it holds.");

                cup.ClassId = 1;
                fakes.Detector.Boxes[0] = cup;
                yield return new WaitForSecondsRealtime(ShortWait);
                CollectionAssert.AreEqual(new[] { 0.5f, 0.5f }, kicks, "A switched lock pulses again.");
            }
            finally
            {
                VisorEffects.Kicked -= kicked;
                app.State.EffectsEnabled = effects;
                app.Modes.Set(VisorModeIds.Standard);
                app.Rebuild();
            }
        }

        [UnityTest]
        public IEnumerator HoldToScan_PublishesPhasesAndCompleted()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var seen = new List<string>();
            var phases = app.Events.Subscribe<ScanPhaseChanged>(e => seen.Add(e.From + ">" + e.To));
            var completed = app.Events.Subscribe<ScanCompleted>(
                e => seen.Add("completed " + e.Label + " " + (e.Distance > 0f)));
            try
            {
                app.Modes.Set(fakes.CreateMode());
                yield return new WaitForSecondsRealtime(ShortWait);
                fakes.TriggerHeld = true;
                yield return new WaitForSecondsRealtime(2f);

                CollectionAssert.AreEqual(new[]
                {
                    "searching>locked", "locked>scanning", "scanning>complete", "completed cup True"
                }, seen);
            }
            finally
            {
                phases.Dispose();
                completed.Dispose();
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator DetailedOff_PublishesNoDetectorResult()
        {
            var app = Prepare();
            var fakes = new ScanFakes();
            var log = app.Services.Get<HudLogService>().Recent;
            bool detailed = HudLog.Detailed;
            try
            {
                HudLog.Detailed = false;
                int before = log.Version;
                app.Modes.Set(fakes.CreateMode());
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.Greater(fakes.Detector.ResultId, 0, "The detector should have run.");
                Assert.IsFalse(Logged(log, before, "detector.result"));

                HudLog.Detailed = true;
                before = log.Version;
                yield return Frames(3);
                Assert.IsTrue(Logged(log, before, "detector.result"), "With detail on, each result is logged.");
            }
            finally
            {
                HudLog.Detailed = detailed;
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        /// <summary>Whether such an event was written after the buffer had this version.</summary>
        static bool Logged(LogBuffer log, int since, string name)
        {
            int written = Mathf.Min(log.Version - since, log.Count);
            for (int i = 0; i < written; i++)
                if (log.FromNewest(i).Event == name) return true;
            return false;
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            app.SwitchProfile("workbench");
            return app;
        }

        static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        static void AssertSuspended(HudApp app, ScanFakes fakes)
        {
            Assert.AreEqual(0, app.Rig.ToolLayer.childCount, "A suspended scan should draw nothing.");
            Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
            Assert.IsFalse(fakes.Feed.Running, "A suspended scan should stop the camera.");
        }

        static void AssertRunning(HudApp app, ScanFakes fakes)
        {
            Assert.Greater(app.Rig.ToolLayer.childCount, 0, "The overlay should come back.");
            Assert.IsTrue(fakes.Feed.Running, "The camera should start again.");
        }
    }
}
