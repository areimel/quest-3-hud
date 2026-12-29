using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Runs the one shared timer whether or not a widget is showing it (PRD section 6.3), and raises
    /// the alert when a countdown or Pomodoro phase ends.
    /// </summary>
    public sealed class TimerService : IHudService
    {
        /// <summary>Later than this and the wearer is told how long ago it ended.</summary>
        const long OverdueAfterMs = 5000;
        const float AlertSeconds = 4f;

        readonly HudApp app;

        public TimerService(HudApp app) { this.app = app; }

        public TimerState State { get { return app.State.Timer; } }

        public void Tick(HudTime now)
        {
            var timer = State;
            var ended = TimerEngine.Update(timer, now.UtcMs);
            if (ended.Kind == TimerEventKind.None) return;

            bool overdue = ended.OverdueMs > OverdueAfterMs;
            string title, message;
            if (ended.Kind == TimerEventKind.CountdownFinished)
            {
                bool named = !string.IsNullOrEmpty(timer.Label);
                title = overdue ? "Timer overdue" : "Timer";
                if (overdue) message = (named ? timer.Label + " " : "") + "ended " + Ago(ended.OverdueMs);
                else message = named ? timer.Label : "Time's up";
            }
            else
            {
                title = overdue ? "Pomodoro overdue" : "Pomodoro";
                message = ended.NewPhase == PomodoroPhase.Break ? "Break time" : "Back to work";
                if (overdue) message += " - " + Ago(ended.OverdueMs);
            }

            app.Alerts.Show(title, message, alert: true, seconds: AlertSeconds);
            TimerEngine.Acknowledge(timer);
            app.MarkStateDirty();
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

        static string Ago(long ms)
        {
            long seconds = ms / 1000;
            if (seconds < 60) return seconds + " s ago";
            long minutes = seconds / 60;
            if (minutes < 60) return minutes + " min ago";
            return minutes / 60 + " h " + minutes % 60 + " min ago";
        }
    }
}
