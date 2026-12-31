using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>The headset's two phone settings in the saved state.</summary>
    public sealed class PhoneStateTests
    {
        [Test]
        public void ThePhoneIsUsedUnlessToldOtherwise()
        {
            var state = new AppState();
            Assert.IsTrue(state.UsePhoneLocation);
            Assert.IsTrue(state.UsePhoneNorth);
        }

        [Test]
        public void SwitchingThePhoneOffSurvivesSaving()
        {
            var state = new AppState { UsePhoneLocation = false, UsePhoneNorth = false };
            AppState read;
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(state), out read));
            Assert.IsFalse(read.UsePhoneLocation);
            Assert.IsFalse(read.UsePhoneNorth);
        }

        [Test]
        public void AnOlderSavedStateLoadsWithBothOn()
        {
            AppState read;
            Assert.IsTrue(HudJson.TryRead("{\"version\":1}", out read));
            Assert.IsTrue(read.UsePhoneLocation);
            Assert.IsTrue(read.UsePhoneNorth);
        }

        [Test]
        public void TheSettingsAreNotSynced()
        {
            var state = new AppState { UsePhoneLocation = false, UsePhoneNorth = false };
            state.Normalise();
            string prefs = HudDocuments.WritePrefs(state).ToString();
            Assert.Less(prefs.IndexOf("usePhone", StringComparison.OrdinalIgnoreCase), 0);
        }
    }
}
