using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Runs the one shared timer whether or not a widget is showing it (PRD section 6.3), and raises
    /// the alert when a countdown or Pomodoro phase ends.
    /// </summary>
    public sealed class TimerService : IHudService
    {
        readonly HudApp app;
        /// <summary>The finish time of the alert already raised in this run of the app.</summary>
        long alertedDueUtcMs;
        bool listening;

        public TimerService(HudApp app) { this.app = app; }

        public TimerState State { get { return app.State.Timer; } }

        public void Tick(HudTime now)
        {
            Listen();
            ApplyProfileMode(now);

            var timer = State;
            if (TimerEngine.Update(timer, now.UtcMs).Kind != TimerEventKind.None) app.MarkStateDirty();

            // The alert stays pending until the wearer acknowledges it, so one that was never seen
            // is raised again after a restart.
            if (!timer.AlertPending || timer.AlertDueUtcMs == alertedDueUtcMs) return;
            alertedDueUtcMs = timer.AlertDueUtcMs;
            var text = TimerAlertText.For(timer, now.UtcMs);
            app.Alerts.Alert(text.Title, text.Message);
        }

        public void Toggle()
        {
            TimerEngine.Toggle(State, HudTime.Now.UtcMs);
            app.MarkStateDirty();
        }

        public void Reset()
        {
            TimerEngine.Reset(State, HudTime.Now.UtcMs);
            app.MarkStateDirty();
        }

        public void SetMode(TimerMode mode)
        {
            TimerEngine.SetMode(State, mode, HudTime.Now.UtcMs);
            app.MarkStateDirty();
        }

        public void NextMode() { SetMode(TimerView.NextMode(State.Mode)); }

        /// <summary>Switches to a countdown of this length, stopped and full.</summary>
        public void SetCountdown(long durationMs)
        {
            TimerEngine.SetCountdown(State, durationMs, HudTime.Now.UtcMs);
            app.MarkStateDirty();
        }

        /// <summary>Picks the next longer preset, wrapping round to the shortest.</summary>
        public void NextPreset()
        {
            var presets = TimerEngine.PresetsMs;
            long next = presets[0];
            for (int i = 0; i < presets.Length; i++)
            {
                if (presets[i] <= State.DurationMs) continue;
                next = presets[i];
                break;
            }
            SetCountdown(next);
        }

        /// <summary>
        /// The "mode" option of the active profile's timer. Handled here rather than in the widget, so
        /// that rebuilding the HUD never changes the shared timer.
        /// </summary>
        void ApplyProfileMode(HudTime now)
        {
            string mode = "";
            foreach (var group in app.Active.Groups)
                foreach (var placement in group.Widgets)
                    if (mode.Length == 0 && placement.Widget == "timers") mode = placement.Option("mode", "");

            if (TimerEngine.ApplyDefaultMode(State, app.Active.Id, mode, now.UtcMs)) app.MarkStateDirty();
        }

        /// <summary>
        /// The overlay reports no acknowledgement, so this follows the two presses that make the app
        /// call <see cref="AlertOverlay.Acknowledge"/>. The input does not exist yet at construction.
        /// </summary>
        void Listen()
        {
            if (listening || app.Input == null) return;
            listening = true;
            app.Input.RecentrePressed += Acknowledged;
            app.Input.EditModePressed += Acknowledged;
        }

        void Acknowledged()
        {
            if (!State.AlertPending || State.AlertDueUtcMs != alertedDueUtcMs) return;
            TimerEngine.Acknowledge(State);
            app.MarkStateDirty();
        }
    }
}
