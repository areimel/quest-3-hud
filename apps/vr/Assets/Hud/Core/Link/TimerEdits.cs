using System;

namespace Hud.Core
{
    /// <summary>
    /// Tells what the timer did by itself from what someone did to it. Its own changes must not beat an
    /// edit made on the PC meanwhile (protocol 6.2).
    /// </summary>
    public static class TimerEdits
    {
        public static TimerState Copy(TimerState timer)
        {
            return new TimerState
            {
                Mode = timer.Mode,
                Running = timer.Running,
                DurationMs = timer.DurationMs,
                AnchorUtcMs = timer.AnchorUtcMs,
                AccumulatedMs = timer.AccumulatedMs,
                Label = timer.Label,
                Phase = timer.Phase,
                WorkMs = timer.WorkMs,
                BreakMs = timer.BreakMs,
                CompletedPomodoros = timer.CompletedPomodoros,
                AlertPending = timer.AlertPending,
                AlertDueUtcMs = timer.AlertDueUtcMs,
                DefaultModeKey = timer.DefaultModeKey
            };
        }

        /// <summary>True while a time of the timer means something: it is counting, or an alert has a due time.</summary>
        public static bool HoldsTime(TimerState timer) { return timer.Running || timer.AlertDueUtcMs > 0; }

        /// <summary>How far the clock offset of two connections may move one finish time.</summary>
        public const long AlertJitterMs = 1000;

        /// <summary>
        /// Keeps the present alert's finish time on an arriving timer that names the same one a little
        /// differently, so that the alert is not raised again.
        /// </summary>
        public static void KeepAlertDue(TimerState present, TimerState arriving)
        {
            if (present == null || present.AlertDueUtcMs <= 0 || arriving.AlertDueUtcMs <= 0) return;
            if (Math.Abs(arriving.AlertDueUtcMs - present.AlertDueUtcMs) <= AlertJitterMs)
                arriving.AlertDueUtcMs = present.AlertDueUtcMs;
        }

        /// <summary>
        /// True when a countdown ending, a Pomodoro phase turning or a profile's default mode explains the
        /// whole difference.
        /// </summary>
        public static bool IsAutomatic(TimerState before, TimerState after, long nowUtcMs)
        {
            TimerState expected = Copy(before);
            TimerEngine.Update(expected, nowUtcMs);
            if (Same(expected, after)) return true;

            // A default mode is applied only to an untouched timer, and notes the profile in the key.
            if (string.Equals(before.DefaultModeKey, after.DefaultModeKey, StringComparison.Ordinal)
                || before.Running || before.AccumulatedMs != 0)
                return false;
            expected = Copy(before);
            TimerEngine.SetMode(expected, after.Mode, after.AnchorUtcMs);
            return Same(expected, after);
        }

        static bool Same(TimerState a, TimerState b)
        {
            return HudDocuments.Hash(HudDocuments.Write(a, 0)) == HudDocuments.Hash(HudDocuments.Write(b, 0));
        }
    }
}
