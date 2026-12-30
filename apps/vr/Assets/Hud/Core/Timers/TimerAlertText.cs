namespace Hud.Core
{
    /// <summary>The words of the alert for a finished countdown or Pomodoro phase.</summary>
    public readonly struct TimerAlertText
    {
        public readonly string Title;
        public readonly string Message;

        private TimerAlertText(string title, string message)
        {
            Title = title;
            Message = message;
        }

        /// <summary>For a state whose alert is pending.</summary>
        public static TimerAlertText For(TimerState s, long nowUtcMs)
        {
            long late = nowUtcMs - s.AlertDueUtcMs;
            bool overdue = late > TimerView.OverdueAfterMs;

            if (s.Mode == TimerMode.Pomodoro)
            {
                string next = s.Phase == PomodoroPhase.Break ? "Break time" : "Back to work";
                if (overdue) next += " - " + Ago(late);
                return new TimerAlertText(overdue ? "Pomodoro overdue" : "Pomodoro", next);
            }

            bool named = !string.IsNullOrEmpty(s.Label);
            if (overdue)
                return new TimerAlertText("Timer overdue", (named ? s.Label + " ended " : "Ended ") + Ago(late));
            return new TimerAlertText("Timer", named ? s.Label : "Time's up");
        }

        public static string Ago(long ms)
        {
            long seconds = ms / 1000;
            if (seconds < 60) return seconds + " s ago";
            long minutes = seconds / 60;
            if (minutes < 60) return minutes + " min ago";
            return minutes / 60 + " h " + minutes % 60 + " min ago";
        }
    }
}
