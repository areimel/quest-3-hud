using Hud.Core;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Hud.Tests
{
    public class TimerEngineTests
    {
        private const long T0 = 1700000000000L;
        private const long Sec = 1000L;
        private const long Min = 60 * Sec;

        private static TimerState Running(TimerMode mode)
        {
            var s = new TimerState { Mode = mode };
            TimerEngine.Start(s, T0);
            return s;
        }

        [Test]
        public void Defaults_AreAFiveMinuteStoppedCountdown()
        {
            var s = new TimerState();

            Assert.AreEqual(TimerMode.Countdown, s.Mode);
            Assert.IsFalse(s.Running);
            Assert.AreEqual(5 * Min, s.DurationMs);
            Assert.AreEqual(25 * Min, s.WorkMs);
            Assert.AreEqual(5 * Min, s.BreakMs);
            Assert.AreEqual("", s.Label);
            CollectionAssert.AreEqual(new[] { Min, 5 * Min, 10 * Min, 25 * Min }, TimerEngine.PresetsMs);
        }

        [Test]
        public void PauseAndResume_AccumulateOnlyRunningTime()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Pause(s, T0 + 10 * Sec);
            Assert.AreEqual(10 * Sec, TimerEngine.ElapsedMs(s, T0 + Min));

            TimerEngine.Start(s, T0 + Min);
            Assert.AreEqual(15 * Sec, TimerEngine.ElapsedMs(s, T0 + Min + 5 * Sec));
            Assert.AreEqual(5 * Min - 15 * Sec, TimerEngine.RemainingMs(s, T0 + Min + 5 * Sec));
        }

        [Test]
        public void RepeatedStartAndPause_DoNotCorruptElapsed()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Start(s, T0 + 5 * Sec);
            Assert.AreEqual(8 * Sec, TimerEngine.ElapsedMs(s, T0 + 8 * Sec));

            TimerEngine.Pause(s, T0 + 8 * Sec);
            TimerEngine.Pause(s, T0 + 20 * Sec);
            Assert.AreEqual(8 * Sec, TimerEngine.ElapsedMs(s, T0 + 30 * Sec));
        }

        [Test]
        public void Toggle_StartsThenPauses()
        {
            var s = new TimerState();
            TimerEngine.Toggle(s, T0);
            Assert.IsTrue(s.Running);

            TimerEngine.Toggle(s, T0 + 3 * Sec);
            Assert.IsFalse(s.Running);
            Assert.AreEqual(3 * Sec, s.AccumulatedMs);
        }

        [Test]
        public void Countdown_FinishesExactlyOnceWithOverdue()
        {
            var s = Running(TimerMode.Countdown);
            Assert.AreEqual(TimerEventKind.None, TimerEngine.Update(s, T0 + 5 * Min - 1).Kind);

            var e = TimerEngine.Update(s, T0 + 65 * Min);

            Assert.AreEqual(TimerEventKind.CountdownFinished, e.Kind);
            Assert.AreEqual(60 * Min, e.OverdueMs);
            Assert.IsFalse(s.Running);
            Assert.IsTrue(s.AlertPending);
            Assert.AreEqual(T0 + 5 * Min, s.AlertDueUtcMs);
            Assert.AreEqual(0, TimerEngine.RemainingMs(s, T0 + 65 * Min));
            Assert.AreEqual(1f, TimerEngine.Progress(s, T0 + 65 * Min), 0.0001f);
            Assert.AreEqual(TimerEventKind.None, TimerEngine.Update(s, T0 + 66 * Min).Kind);
        }

        [Test]
        public void Countdown_FinishTimeAccountsForAPause()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Pause(s, T0 + 2 * Min);
            TimerEngine.Start(s, T0 + 10 * Min);

            var e = TimerEngine.Update(s, T0 + 13 * Min + 2 * Sec);

            Assert.AreEqual(2 * Sec, e.OverdueMs);
            Assert.AreEqual(T0 + 13 * Min, s.AlertDueUtcMs);
        }

        [Test]
        public void PauseAfterExpiry_StillReportsTheFinish()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Pause(s, T0 + 6 * Min);

            Assert.AreEqual(TimerEventKind.CountdownFinished, TimerEngine.Update(s, T0 + 6 * Min).Kind);
        }

        [Test]
        public void StartAfterFinish_RestartsFromFull()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Update(s, T0 + 5 * Min);

            TimerEngine.Start(s, T0 + 7 * Min);

            Assert.IsTrue(s.Running);
            Assert.IsFalse(s.AlertPending);
            Assert.AreEqual(5 * Min, TimerEngine.RemainingMs(s, T0 + 7 * Min));
            Assert.AreEqual(TimerEventKind.CountdownFinished, TimerEngine.Update(s, T0 + 12 * Min).Kind);
        }

        [Test]
        public void Acknowledge_ClearsTheAlert()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Update(s, T0 + 5 * Min);

            TimerEngine.Acknowledge(s);

            Assert.IsFalse(s.AlertPending);
        }

        [Test]
        public void Pomodoro_FlipsPhaseAnchoredAtPhaseEnd()
        {
            var s = Running(TimerMode.Pomodoro);

            var e = TimerEngine.Update(s, T0 + 25 * Min + 3 * Sec);

            Assert.AreEqual(TimerEventKind.PomodoroPhaseChanged, e.Kind);
            Assert.AreEqual(PomodoroPhase.Break, e.NewPhase);
            Assert.AreEqual(3 * Sec, e.OverdueMs);
            Assert.IsTrue(s.Running);
            Assert.IsTrue(s.AlertPending);
            Assert.AreEqual(1, s.CompletedPomodoros);
            Assert.AreEqual(T0 + 25 * Min, s.AnchorUtcMs);
            Assert.AreEqual(5 * Min - 3 * Sec, TimerEngine.RemainingMs(s, T0 + 25 * Min + 3 * Sec));
            Assert.AreEqual(TimerEventKind.None, TimerEngine.Update(s, T0 + 26 * Min).Kind);

            var back = TimerEngine.Update(s, T0 + 30 * Min);
            Assert.AreEqual(PomodoroPhase.Work, back.NewPhase);
            Assert.AreEqual(1, s.CompletedPomodoros);
        }

        [Test]
        public void Pomodoro_CatchesUpThroughSeveralPhasesInOneCall()
        {
            var s = Running(TimerMode.Pomodoro);

            // Cycles of 30 min: two whole cycles, then 25 min of work, then 2 min of break.
            var e = TimerEngine.Update(s, T0 + 87 * Min);

            Assert.AreEqual(PomodoroPhase.Break, e.NewPhase);
            Assert.AreEqual(2 * Min, e.OverdueMs);
            Assert.AreEqual(3, s.CompletedPomodoros);
            Assert.AreEqual(T0 + 85 * Min, s.AnchorUtcMs);
            Assert.AreEqual(T0 + 85 * Min, s.AlertDueUtcMs);
            Assert.AreEqual(3 * Min, TimerEngine.RemainingMs(s, T0 + 87 * Min));
        }

        [Test]
        public void Pomodoro_ZeroLengthPhasesAreTreatedAsOneSecond()
        {
            var s = new TimerState { Mode = TimerMode.Pomodoro, WorkMs = 0, BreakMs = -5 };
            TimerEngine.Start(s, T0);

            var e = TimerEngine.Update(s, T0 + 3 * Sec);

            Assert.AreEqual(PomodoroPhase.Break, e.NewPhase);
            Assert.AreEqual(2, s.CompletedPomodoros);
            Assert.AreEqual(T0 + 3 * Sec, s.AnchorUtcMs);
        }

        [Test]
        public void Stopwatch_CountsUpAndNeverFinishes()
        {
            var s = Running(TimerMode.Stopwatch);
            long later = T0 + 90 * Min + 999;

            Assert.AreEqual(TimerEventKind.None, TimerEngine.Update(s, later).Kind);
            Assert.IsTrue(s.Running);
            Assert.AreEqual(0, TimerEngine.RemainingMs(s, later));
            Assert.AreEqual(0f, TimerEngine.Progress(s, later), 0.0001f);
            Assert.AreEqual("1:30:00", TimerEngine.DisplayTime(s, later));
        }

        [Test]
        public void Reset_StopsZeroesAndReturnsToWork()
        {
            var s = Running(TimerMode.Pomodoro);
            TimerEngine.Update(s, T0 + 26 * Min);

            TimerEngine.Reset(s, T0 + 27 * Min);

            Assert.IsFalse(s.Running);
            Assert.IsFalse(s.AlertPending);
            Assert.AreEqual(PomodoroPhase.Work, s.Phase);
            Assert.AreEqual(0, TimerEngine.ElapsedMs(s, T0 + 30 * Min));
            Assert.AreEqual(1, s.CompletedPomodoros);
        }

        [Test]
        public void SetModeAndSetCountdown_SwitchAndReset()
        {
            var s = Running(TimerMode.Countdown);

            TimerEngine.SetMode(s, TimerMode.Stopwatch, T0 + Min);
            Assert.AreEqual(TimerMode.Stopwatch, s.Mode);
            Assert.IsFalse(s.Running);
            Assert.AreEqual(0, s.AccumulatedMs);

            TimerEngine.Start(s, T0 + Min);
            TimerEngine.SetCountdown(s, 10 * Min, T0 + 2 * Min);
            Assert.AreEqual(TimerMode.Countdown, s.Mode);
            Assert.AreEqual(10 * Min, s.DurationMs);
            Assert.IsFalse(s.Running);
            Assert.AreEqual(10 * Min, TimerEngine.RemainingMs(s, T0 + 3 * Min));
        }

        [Test]
        public void Progress_IsTheElapsedFraction()
        {
            var s = Running(TimerMode.Countdown);

            Assert.AreEqual(0.5f, TimerEngine.Progress(s, T0 + 150 * Sec), 0.0001f);
        }

        [Test]
        public void FormatClock_FloorsAndSwitchesAtOneHour()
        {
            Assert.AreEqual("00:00", TimerEngine.FormatClock(0));
            Assert.AreEqual("00:00", TimerEngine.FormatClock(-5000));
            Assert.AreEqual("00:59", TimerEngine.FormatClock(59999));
            Assert.AreEqual("59:59", TimerEngine.FormatClock(60 * Min - 1));
            Assert.AreEqual("1:00:00", TimerEngine.FormatClock(60 * Min));
        }

        [Test]
        public void DisplayTime_CeilsRemainingToWholeSeconds()
        {
            var s = new TimerState();
            TimerEngine.SetCountdown(s, Min, T0);
            TimerEngine.Start(s, T0);

            Assert.AreEqual("01:00", TimerEngine.DisplayTime(s, T0 + 1));
            Assert.AreEqual("01:00", TimerEngine.DisplayTime(s, T0 + 800));
            Assert.AreEqual("00:59", TimerEngine.DisplayTime(s, T0 + Sec));
            Assert.AreEqual("00:01", TimerEngine.DisplayTime(s, T0 + Min - 1));
            Assert.AreEqual("00:00", TimerEngine.DisplayTime(s, T0 + Min));
        }

        [Test]
        public void ClockGoingBackwards_NeverGivesNegativeElapsed()
        {
            var s = Running(TimerMode.Countdown);

            Assert.AreEqual(0, TimerEngine.ElapsedMs(s, T0 - Min));
            Assert.AreEqual(5 * Min, TimerEngine.RemainingMs(s, T0 - Min));
            Assert.AreEqual(TimerEventKind.None, TimerEngine.Update(s, T0 - Min).Kind);

            TimerEngine.Pause(s, T0 - Min);
            Assert.AreEqual(0, s.AccumulatedMs);
        }

        [Test]
        public void JsonRoundTrip_PreservesARunningTimer()
        {
            var s = Running(TimerMode.Pomodoro);
            s.Label = "Solder";
            TimerEngine.Update(s, T0 + 26 * Min);

            var copy = JsonConvert.DeserializeObject<TimerState>(JsonConvert.SerializeObject(s));

            Assert.AreEqual(s.Mode, copy.Mode);
            Assert.AreEqual(s.Running, copy.Running);
            Assert.AreEqual(s.DurationMs, copy.DurationMs);
            Assert.AreEqual(s.AnchorUtcMs, copy.AnchorUtcMs);
            Assert.AreEqual(s.AccumulatedMs, copy.AccumulatedMs);
            Assert.AreEqual("Solder", copy.Label);
            Assert.AreEqual(PomodoroPhase.Break, copy.Phase);
            Assert.AreEqual(s.WorkMs, copy.WorkMs);
            Assert.AreEqual(s.BreakMs, copy.BreakMs);
            Assert.AreEqual(1, copy.CompletedPomodoros);
            Assert.IsTrue(copy.AlertPending);
            Assert.AreEqual(s.AlertDueUtcMs, copy.AlertDueUtcMs);
        }

        [Test]
        public void DefaultMode_AppliesWhenTheProfileChangesAndNotAgain()
        {
            var s = new TimerState();

            Assert.IsTrue(TimerEngine.ApplyDefaultMode(s, "desk", "pomodoro", T0));
            Assert.AreEqual(TimerMode.Pomodoro, s.Mode);

            TimerEngine.SetMode(s, TimerMode.Countdown, T0);
            Assert.IsFalse(TimerEngine.ApplyDefaultMode(s, "desk", "pomodoro", T0));
            Assert.AreEqual(TimerMode.Countdown, s.Mode);

            TimerEngine.ApplyDefaultMode(s, "workbench", "", T0);
            Assert.AreEqual(TimerMode.Countdown, s.Mode);
            TimerEngine.ApplyDefaultMode(s, "desk", "pomodoro", T0);
            Assert.AreEqual(TimerMode.Pomodoro, s.Mode);
        }

        [Test]
        public void DefaultMode_LeavesAUsedTimerAndIgnoresUnknownNames()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.ApplyDefaultMode(s, "desk", "Pomodoro", T0 + Sec);
            Assert.AreEqual(TimerMode.Countdown, s.Mode);
            Assert.IsTrue(s.Running);

            var idle = new TimerState();
            TimerEngine.ApplyDefaultMode(idle, "a", "17", T0);
            TimerEngine.ApplyDefaultMode(idle, "b", "egg", T0);
            Assert.AreEqual(TimerMode.Countdown, idle.Mode);
        }

        [Test]
        public void View_OffersTheControlsThatFitTheState()
        {
            var s = new TimerState();
            var idle = TimerView.From(s, T0);
            Assert.AreEqual("Start", idle.PrimaryLabel);
            Assert.AreEqual("Countdown", idle.Caption);
            Assert.AreEqual("05:00", idle.Time);
            Assert.AreEqual("5 min", idle.Length);
            Assert.IsTrue(idle.CanSetLength);
            Assert.IsFalse(idle.CanReset);

            TimerEngine.Start(s, T0);
            var running = TimerView.From(s, T0 + Min);
            Assert.AreEqual("Pause", running.PrimaryLabel);
            Assert.IsTrue(running.Running);
            Assert.IsFalse(running.CanSetLength);
            Assert.AreEqual(0.2f, running.Progress, 0.0001f);

            TimerEngine.Pause(s, T0 + Min);
            var paused = TimerView.From(s, T0 + 2 * Min);
            Assert.AreEqual("Resume", paused.PrimaryLabel);
            Assert.IsTrue(paused.CanReset);
            Assert.IsFalse(paused.CanSetLength);
        }

        [Test]
        public void View_MarksAnEndingAndAFinishedCountdown()
        {
            var s = Running(TimerMode.Countdown);
            var ending = TimerView.From(s, T0 + 5 * Min - 9 * Sec);
            Assert.IsTrue(ending.Urgent);
            Assert.AreEqual("Countdown, ending", ending.Caption);

            TimerEngine.Update(s, T0 + 5 * Min);
            var done = TimerView.From(s, T0 + 5 * Min);
            Assert.IsFalse(done.Urgent);
            Assert.AreEqual("Countdown, done", done.Caption);
            Assert.AreEqual("Start", done.PrimaryLabel);
            Assert.IsTrue(done.CanReset);
        }

        [Test]
        public void View_DescribesPomodoroPhasesAndSessions()
        {
            var s = Running(TimerMode.Pomodoro);
            Assert.AreEqual("Pomodoro, work", TimerView.From(s, T0).Caption);
            Assert.AreEqual("", TimerView.From(s, T0).Detail);

            TimerEngine.Update(s, T0 + 25 * Min);
            var rest = TimerView.From(s, T0 + 25 * Min);
            Assert.AreEqual("Pomodoro, break", rest.Caption);
            Assert.AreEqual("1 done", rest.Detail);
        }

        [Test]
        public void AlertText_SaysHowLateItIs()
        {
            var s = Running(TimerMode.Countdown);
            TimerEngine.Update(s, T0 + 5 * Min);

            var prompt = TimerAlertText.For(s, T0 + 5 * Min);
            Assert.AreEqual("Timer", prompt.Title);
            Assert.AreEqual("Time's up", prompt.Message);

            var late = TimerAlertText.For(s, T0 + 7 * Min);
            Assert.AreEqual("Timer overdue", late.Title);
            Assert.AreEqual("Ended 2 min ago", late.Message);
            Assert.AreEqual("1 h 5 min ago", TimerAlertText.Ago(65 * Min));
        }
    }
}
