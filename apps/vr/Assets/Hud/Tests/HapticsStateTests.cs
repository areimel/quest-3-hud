using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>The headset's haptics setting in the saved state.</summary>
    public sealed class HapticsStateTests
    {
        [Test]
        public void Haptics_Default_On_And_Round_Trip()
        {
            Assert.IsTrue(new AppState().HapticsEnabled);

            AppState read;
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(new AppState { HapticsEnabled = false }), out read));
            Assert.IsFalse(read.HapticsEnabled);

            Assert.IsTrue(HudJson.TryRead("{\"version\":1}", out read));
            Assert.IsTrue(read.HapticsEnabled);
        }

        [Test]
        public void Haptics_Is_Not_In_The_Synced_Document()
        {
            var state = new AppState { HapticsEnabled = false };
            state.Normalise();
            string prefs = HudDocuments.WritePrefs(state).ToString();
            Assert.Less(prefs.IndexOf("haptics", StringComparison.OrdinalIgnoreCase), 0);
        }
    }
}
