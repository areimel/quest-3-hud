namespace Hud.Core
{
    /// <summary>
    /// What the timer says and offers at one moment: the words, the gauge level and which controls
    /// make sense. The widget only draws it.
    /// </summary>
    public readonly struct TimerView
    {
        public const long UrgentMs = 10000;
        /// <summary>Later than this and the wearer is told how long ago it ended.</summary>
        public const long OverdueAfterMs = 5000;

        /// <summary>The mode, and the phase or state where it matters.</summary>
        public readonly string Caption;
        /// <summary>Secondary: completed work sessions or the countdown's name. Empty when there is none.</summary>
        public readonly string Detail;
        public readonly string Time;
        /// <summary>Elapsed share of the countdown or phase, 0 to 1. Always 0 for the stopwatch.</summary>
        public readonly float Progress;
        /// <summary>"Start", "Pause" or "Resume".</summary>
        public readonly string PrimaryLabel;
        public readonly bool Running;
        /// <summary>A running countdown is about to end.</summary>
        public readonly bool Urgent;
        /// <summary>There is something to reset.</summary>
        public readonly bool CanReset;
        /// <summary>An untouched countdown, whose length can be changed without losing anything.</summary>
        public readonly bool CanSetLength;
        /// <summary>The countdown length, for the control that changes it.</summary>
        public readonly string Length;

        private TimerView(TimerState s, long nowUtcMs)
        {
            bool countdown = s.Mode == TimerMode.Countdown;
            bool untouched = !s.Running && s.AccumulatedMs == 0;
            long remaining = TimerEngine.RemainingMs(s, nowUtcMs);
            bool finished = countdown && !s.Running && !untouched && remaining == 0;

            Running = s.Running;
            Urgent = countdown && s.Running && remaining < UrgentMs;
            Time = TimerEngine.DisplayTime(s, nowUtcMs);
            Progress = TimerEngine.Progress(s, nowUtcMs);
            PrimaryLabel = s.Running ? "Pause" : (untouched || finished ? "Start" : "Resume");
            CanReset = !untouched || (s.Mode == TimerMode.Pomodoro && s.Phase == PomodoroPhase.Break);
            CanSetLength = countdown && untouched;
            Length = FormatLength(s.DurationMs);

            if (s.Mode == TimerMode.Pomodoro)
            {
                Caption = s.Phase == PomodoroPhase.Work ? "Pomodoro, work" : "Pomodoro, break";
                Detail = s.CompletedPomodoros > 0 ? s.CompletedPomodoros + " done" : "";
                return;
            }
            Caption = !countdown ? "Stopwatch"
                : finished ? "Countdown, done"
                : Urgent ? "Countdown, ending" : "Countdown";
            Detail = countdown ? s.Label ?? "" : "";
        }

        public static TimerView From(TimerState s, long nowUtcMs) { return new TimerView(s, nowUtcMs); }

        /// <summary>"5 min" for whole minutes, otherwise a clock reading.</summary>
        public static string FormatLength(long ms)
        {
            return ms % 60000 == 0 ? ms / 60000 + " min" : TimerEngine.FormatClock(ms);
        }

        /// <summary>The mode after this one, in the order the Mode control steps through them.</summary>
        public static TimerMode NextMode(TimerMode mode)
        {
            return mode == TimerMode.Countdown ? TimerMode.Stopwatch
                : mode == TimerMode.Stopwatch ? TimerMode.Pomodoro : TimerMode.Countdown;
        }
    }
}
