namespace Hud.Core
{
    public enum TimerMode { Countdown, Stopwatch, Pomodoro }

    public enum PomodoroPhase { Work, Break }

    public enum TimerEventKind { None, CountdownFinished, PomodoroPhaseChanged }

    /// <summary>
    /// The one app-level timer, persisted as JSON. It holds only timestamps and totals,
    /// so it stays correct across pause, headset sleep and app restart.
    /// </summary>
    public sealed class TimerState
    {
        public TimerMode Mode { get; set; } = TimerMode.Countdown;

        public bool Running { get; set; }

        /// <summary>Countdown length.</summary>
        public long DurationMs { get; set; } = 5 * 60 * 1000;

        /// <summary>When the timer was last started or resumed.</summary>
        public long AnchorUtcMs { get; set; }

        /// <summary>Elapsed time before the last resume (within the current phase for Pomodoro).</summary>
        public long AccumulatedMs { get; set; }

        public string Label { get; set; } = "";

        public PomodoroPhase Phase { get; set; } = PomodoroPhase.Work;

        public long WorkMs { get; set; } = 25 * 60 * 1000;

        public long BreakMs { get; set; } = 5 * 60 * 1000;

        public int CompletedPomodoros { get; set; }

        /// <summary>Set when something finished, cleared by Acknowledge.</summary>
        public bool AlertPending { get; set; }

        /// <summary>The moment it actually finished, for showing "overdue by".</summary>
        public long AlertDueUtcMs { get; set; }

        /// <summary>Which profile's default mode was last dealt with. See TimerEngine.ApplyDefaultMode.</summary>
        public string DefaultModeKey { get; set; } = "";
    }

    /// <summary>What a call to TimerEngine.Update detected.</summary>
    public readonly struct TimerEvent
    {
        public readonly TimerEventKind Kind;

        /// <summary>How long ago it finished.</summary>
        public readonly long OverdueMs;

        /// <summary>The phase now running. Only meaningful for PomodoroPhaseChanged.</summary>
        public readonly PomodoroPhase NewPhase;

        public TimerEvent(TimerEventKind kind, long overdueMs, PomodoroPhase newPhase)
        {
            Kind = kind;
            OverdueMs = overdueMs;
            NewPhase = newPhase;
        }
    }
}
