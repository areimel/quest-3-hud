using System;
using Hud.Core;

namespace Hud
{
    /// <summary>What the HUD does by itself when something happens: the pulses through the visor.</summary>
    public sealed class HudReactions : IDisposable
    {
        const float ThemePulse = 0.6f, AlertPulse = 1f, LockPulse = 0.5f;

        readonly IDisposable rebuilt, alerted, locked;

        public HudReactions(HudApp app)
        {
            rebuilt = app.Events.Subscribe<AppRebuilt>(OnRebuilt);
            alerted = app.Events.Subscribe<AlertRaised>(OnAlert);
            locked = app.Events.Subscribe<ScanLockChanged>(OnLock);
        }

        public void Dispose()
        {
            rebuilt.Dispose();
            alerted.Dispose();
            locked.Dispose();
        }

        static void OnRebuilt(AppRebuilt e)
        {
            if (e.Animated && e.ThemeChanged) VisorEffects.Kick(ThemePulse);
        }

        static void OnAlert(AlertRaised e) { VisorEffects.Kick(AlertPulse); }

        static void OnLock(ScanLockChanged e)
        {
            if (e.Change == LockChange.Acquired || e.Change == LockChange.Switched) VisorEffects.Kick(LockPulse);
        }
    }
}
