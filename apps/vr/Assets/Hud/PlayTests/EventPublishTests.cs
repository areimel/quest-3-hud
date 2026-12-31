using System;
using System.Collections;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>What the app publishes on its bus, and the pulses that now follow from it.</summary>
    public sealed class EventPublishTests
    {
        /// <summary>Longer than the least time between two pulses.</summary>
        const float PulseGap = 1.2f;
        /// <summary>A theme whose entrance starts a pulse of its own, which the theme change's must beat.</summary>
        const string GlitchTheme = "neon-fault";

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

        [Test]
        public void ModeSwitch_PublishesModeChanged()
        {
            var app = Prepare();
            var seen = new List<string>();
            app.Modes.Set(VisorModeIds.Standard);
            var subscription = app.Events.Subscribe<ModeChanged>(e => seen.Add(e.From + ">" + e.To));
            try
            {
                app.Modes.Set(new ScanFakes().CreateMode());
                CollectionAssert.AreEqual(new[] { VisorModeIds.Standard + ">" + VisorModeIds.Scan }, seen);
            }
            finally
            {
                subscription.Dispose();
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator Alert_PublishesRaisedThenAcknowledged_AndStillKicks()
        {
            var app = Prepare();
            var seen = new List<string>();
            var kicks = new List<float>();
            Action<float> kicked = kicks.Add;
            bool effects = app.State.EffectsEnabled;
            int alert = 0;
            var raised = app.Events.Subscribe<AlertRaised>(e => seen.Add("raised " + e.Urgent));
            var acknowledged = app.Events.Subscribe<AlertAcknowledged>(e => seen.Add("acknowledged " + e.Urgent));
            try
            {
                app.State.EffectsEnabled = true;
                app.Rebuild();
                yield return new WaitForSecondsRealtime(PulseGap);
                VisorEffects.Kicked += kicked;

                alert = app.Alerts.Alert("Timer", "Time's up");
                yield return null;
                yield return null;
                app.Alerts.Acknowledge();

                CollectionAssert.AreEqual(new[] { "raised True", "acknowledged True" }, seen);
                CollectionAssert.AreEqual(new[] { 1f }, kicks);
            }
            finally
            {
                VisorEffects.Kicked -= kicked;
                raised.Dispose();
                acknowledged.Dispose();
                app.Alerts.Withdraw(alert);
                app.State.EffectsEnabled = effects;
                app.Rebuild();
            }
        }

        [UnityTest]
        public IEnumerator ThemeSwitch_StillKicks()
        {
            var app = Prepare();
            var kicks = new List<float>();
            Action<float> kicked = kicks.Add;
            bool effects = app.State.EffectsEnabled;
            string theme = app.Active.ThemeId;
            try
            {
                app.State.EffectsEnabled = true;
                app.Rebuild();
                yield return new WaitForSecondsRealtime(PulseGap);
                VisorEffects.Kicked += kicked;

                app.SetTheme(GlitchTheme);

                CollectionAssert.AreEqual(new[] { 0.6f }, kicks);
            }
            finally
            {
                VisorEffects.Kicked -= kicked;
                app.State.EffectsEnabled = effects;
                app.SetTheme(theme);
            }
        }

        [Test]
        public void EditMode_PublishesOnAndOff()
        {
            var app = Prepare();
            var seen = new List<bool>();
            var subscription = app.Events.Subscribe<EditModeChanged>(e => seen.Add(e.On));
            try
            {
                app.Edit.Enter();
                app.Edit.Exit();
                CollectionAssert.AreEqual(new[] { true, false }, seen);
            }
            finally
            {
                subscription.Dispose();
                app.Edit.Exit();
            }
        }

        [Test]
        public void Rebuild_PublishesAppRebuilt()
        {
            var app = Prepare();
            var seen = new List<AppRebuilt>();
            var subscription = app.Events.Subscribe<AppRebuilt>(seen.Add);
            try
            {
                app.Rebuild();

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(app.Active.Id, seen[0].Profile);
                Assert.AreEqual(app.Active.ThemeId, seen[0].Theme);
                Assert.IsFalse(seen[0].Animated);
                Assert.IsFalse(seen[0].ThemeChanged);
            }
            finally { subscription.Dispose(); }
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            app.SwitchProfile("workbench");
            app.Modes.Set(VisorModeIds.Standard);
            return app;
        }
    }
}
