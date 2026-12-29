using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>
    /// Timer rules. All time comes in as Unix epoch milliseconds; the system clock is never read here.
    /// </summary>
    public static class TimerEngine
    {
        private const long MinLengthMs = 1000;

        public static readonly long[] PresetsMs =
        {
            1 * 60 * 1000,
            5 * 60 * 1000,
            10 * 60 * 1000,
            25 * 60 * 1000
        };

        /// <summary>Starts or resumes. A finished countdown starts again from full.</summary>
        public static void Start(TimerState s, long nowUtcMs)
        {
            if (s.Running) return;

            if (s.Mode == TimerMode.Countdown && s.AccumulatedMs >= LengthMs(s))
            {
                s.AccumulatedMs = 0;
                ClearAlert(s);
            }

            s.AnchorUtcMs = nowUtcMs;
            s.Running = true;
        }

        /// <summary>
        /// Pauses. Does nothing if the countdown or phase has already run out, so that
        /// the next Update still reports it.
        /// </summary>
        public static void Pause(TimerState s, long nowUtcMs)
        {
            if (!s.Running) return;

            long elapsed = ElapsedMs(s, nowUtcMs);
            if (s.Mode != TimerMode.Stopwatch && elapsed >= LengthMs(s)) return;

            s.AccumulatedMs = elapsed;
            s.Running = false;
        }

        public static void Toggle(TimerState s, long nowUtcMs)
        {
            if (s.Running) Pause(s, nowUtcMs);
            else Start(s, nowUtcMs);
        }

        /// <summary>Stops and zeroes. CompletedPomodoros is kept.</summary>
        public static void Reset(TimerState s, long nowUtcMs)
        {
            s.Running = false;
            s.AccumulatedMs = 0;
            s.AnchorUtcMs = nowUtcMs;
            s.Phase = PomodoroPhase.Work;
            ClearAlert(s);
        }

        public static void SetMode(TimerState s, TimerMode mode, long nowUtcMs)
        {
            s.Mode = mode;
            Reset(s, nowUtcMs);
        }

        /// <summary>
        /// Applies a profile's preferred mode, once each time that profile (or its preference)
        /// becomes the current one, and only to an untouched timer. A mode the wearer then chooses
        /// stays. Returns true when the state changed and needs saving.
        /// </summary>
        public static bool ApplyDefaultMode(TimerState s, string profileId, string modeName, long nowUtcMs)
        {
            profileId = profileId ?? "";
            modeName = modeName ?? "";
            // Checked every frame, so the key is compared in parts and only built when it changes.
            string key = s.DefaultModeKey;
            if (key != null && key.Length == profileId.Length + 1 + modeName.Length && key[profileId.Length] == '/'
                && key.StartsWith(profileId, StringComparison.Ordinal) && key.EndsWith(modeName, StringComparison.Ordinal))
                return false;
            s.DefaultModeKey = profileId + "/" + modeName;

            TimerMode mode;
            if (!s.Running && s.AccumulatedMs == 0 && Enum.TryParse(modeName, true, out mode)
                && Enum.IsDefined(typeof(TimerMode), mode) && mode != s.Mode)
                SetMode(s, mode, nowUtcMs);
            return true;
        }

        public static void SetCountdown(TimerState s, long durationMs, long nowUtcMs)
        {
            s.Mode = TimerMode.Countdown;
            s.DurationMs = Math.Max(durationMs, MinLengthMs);
            Reset(s, nowUtcMs);
        }

        public static long ElapsedMs(TimerState s, long nowUtcMs)
        {
            long sinceAnchor = s.Running ? Math.Max(0L, nowUtcMs - s.AnchorUtcMs) : 0L;
            return Math.Max(0L, s.AccumulatedMs + sinceAnchor);
        }

        /// <summary>Time left in the countdown or Pomodoro phase; 0 for the stopwatch.</summary>
        public static long RemainingMs(TimerState s, long nowUtcMs)
        {
            if (s.Mode == TimerMode.Stopwatch) return 0;
            return Math.Max(0L, LengthMs(s) - ElapsedMs(s, nowUtcMs));
        }

        public static float Progress(TimerState s, long nowUtcMs)
        {
            if (s.Mode == TimerMode.Stopwatch) return 0f;
            double fraction = (double)ElapsedMs(s, nowUtcMs) / LengthMs(s);
            return (float)Math.Min(1.0, fraction);
        }

        /// <summary>Call often. Each completion is reported exactly once.</summary>
        public static TimerEvent Update(TimerState s, long nowUtcMs)
        {
            if (!s.Running || s.Mode == TimerMode.Stopwatch) return default;

            long length = LengthMs(s);
            if (ElapsedMs(s, nowUtcMs) < length) return default;

            long finishedAt = s.AnchorUtcMs + (length - s.AccumulatedMs);

            if (s.Mode == TimerMode.Countdown)
            {
                s.Running = false;
                s.AccumulatedMs = length;
                RaiseAlert(s, finishedAt);
                return new TimerEvent(TimerEventKind.CountdownFinished, nowUtcMs - finishedAt, s.Phase);
            }

            finishedAt = AdvancePomodoro(s, finishedAt, nowUtcMs);
            RaiseAlert(s, finishedAt);
            return new TimerEvent(TimerEventKind.PomodoroPhaseChanged, nowUtcMs - finishedAt, s.Phase);
        }

        public static void Acknowledge(TimerState s)
        {
            s.AlertPending = false;
        }

        /// <summary>Remaining time (rounded up) or stopwatch elapsed time (rounded down).</summary>
        public static string DisplayTime(TimerState s, long nowUtcMs)
        {
            if (s.Mode == TimerMode.Stopwatch) return FormatClock(ElapsedMs(s, nowUtcMs));

            long remaining = RemainingMs(s, nowUtcMs);
            return FormatClock((remaining + 999) / 1000 * 1000);
        }

        /// <summary>"MM:SS" under an hour, otherwise "H:MM:SS". Rounds down to whole seconds.</summary>
        public static string FormatClock(long ms)
        {
            long totalSeconds = Math.Max(0L, ms) / 1000;
            long hours = totalSeconds / 3600;
            string minutes = (totalSeconds / 60 % 60).ToString("00", CultureInfo.InvariantCulture);
            string seconds = (totalSeconds % 60).ToString("00", CultureInfo.InvariantCulture);

            if (hours == 0) return minutes + ":" + seconds;
            return hours.ToString(CultureInfo.InvariantCulture) + ":" + minutes + ":" + seconds;
        }

        // Length of the countdown or current phase. Never below one second, so bad stored
        // values cannot cause a divide by zero or an endless catch-up loop.
        private static long LengthMs(TimerState s)
        {
            if (s.Mode != TimerMode.Pomodoro) return Math.Max(s.DurationMs, MinLengthMs);
            return Math.Max(s.Phase == PomodoroPhase.Work ? s.WorkMs : s.BreakMs, MinLengthMs);
        }

        // Moves through every phase that has ended by now and returns when the last one ended.
        private static long AdvancePomodoro(TimerState s, long phaseEnd, long nowUtcMs)
        {
            FlipPhase(s, phaseEnd);

            // Skip whole work+break cycles at once after a very long sleep.
            long cycle = Math.Max(s.WorkMs, MinLengthMs) + Math.Max(s.BreakMs, MinLengthMs);
            long cycles = (nowUtcMs - phaseEnd) / cycle;
            if (cycles > 0)
            {
                phaseEnd += cycles * cycle;
                s.AnchorUtcMs = phaseEnd;
                s.CompletedPomodoros = (int)Math.Min(int.MaxValue, s.CompletedPomodoros + cycles);
            }

            while (nowUtcMs - phaseEnd >= LengthMs(s))
            {
                phaseEnd += LengthMs(s);
                FlipPhase(s, phaseEnd);
            }

            return phaseEnd;
        }

        private static void FlipPhase(TimerState s, long phaseEnd)
        {
            if (s.Phase == PomodoroPhase.Work)
            {
                s.CompletedPomodoros++;
                s.Phase = PomodoroPhase.Break;
            }
            else
            {
                s.Phase = PomodoroPhase.Work;
            }

            s.AccumulatedMs = 0;
            s.AnchorUtcMs = phaseEnd;
        }

        private static void RaiseAlert(TimerState s, long dueUtcMs)
        {
            s.AlertPending = true;
            s.AlertDueUtcMs = dueUtcMs;
        }

        private static void ClearAlert(TimerState s)
        {
            s.AlertPending = false;
            s.AlertDueUtcMs = 0;
        }
    }
}
