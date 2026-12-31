// The cases of packages/schema/tests/timer/engine.test.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.docs.TimerState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertSame
import org.junit.Test

private const val T0 = 1_700_000_000_000L
private const val SEC = 1000L
private const val MIN = 60 * SEC

internal val idleTimer = TimerState(
    mode = "Countdown", running = false, durationMs = 5 * MIN, anchorUtcMs = 0, accumulatedMs = 0, label = "",
    phase = "Work", workMs = 25 * MIN, breakMs = 5 * MIN, completedPomodoros = 0, alertPending = false,
    alertDueUtcMs = 0,
)

private fun body(edit: TimerEdit) = (edit as TimerEdit.Ok).timer
private fun running(mode: String) = body(TimerEngine.start(idleTimer.copy(mode = mode), T0))
private fun refused(reason: TimerRefusal) = TimerEdit.Refusal(reason)

class TimerEngineTest {
    @Test fun accumulatesOnlyRunningTime() {
        var t = body(TimerEngine.pause(running("Countdown"), T0 + 10 * SEC))
        assertEquals(10 * SEC, TimerEngine.elapsedMs(t, T0 + MIN))
        t = body(TimerEngine.start(t, T0 + MIN))
        assertEquals(15 * SEC, TimerEngine.elapsedMs(t, T0 + MIN + 5 * SEC))
        assertEquals(5 * MIN - 15 * SEC, TimerEngine.remainingMs(t, T0 + MIN + 5 * SEC))
    }

    @Test fun refusesASecondStartOrPause() {
        val t = running("Countdown")
        assertEquals(refused(TimerRefusal.ALREADY_RUNNING), TimerEngine.start(t, T0 + 5 * SEC))
        val paused = body(TimerEngine.pause(t, T0 + 8 * SEC))
        assertEquals(refused(TimerRefusal.NOT_RUNNING), TimerEngine.pause(paused, T0 + 20 * SEC))
        assertEquals(refused(TimerRefusal.NOT_RUNNING), TimerEngine.pause(t, T0 + 6 * MIN))
    }

    @Test fun finishesACountdownOnce() {
        val t = running("Countdown")
        assertEquals("None", TimerEngine.advance(t, T0 + 5 * MIN - 1).event)
        val done = TimerEngine.advance(t, T0 + 65 * MIN)
        assertEquals("CountdownFinished", done.event)
        assertEquals(60 * MIN, done.overdueMs)
        assertEquals(T0 + 5 * MIN, done.timer.alertDueUtcMs)
        assertEquals("None", TimerEngine.advance(done.timer, T0 + 66 * MIN).event)

        val again = body(TimerEngine.start(done.timer, T0 + 70 * MIN))
        assertEquals(5 * MIN, TimerEngine.remainingMs(again, T0 + 70 * MIN))
        assertEquals(false, again.alertPending)
    }

    @Test fun acknowledgesOnlyAPendingAlert() {
        val seen = body(TimerEngine.acknowledge(running("Countdown"), T0 + 9 * MIN))
        assertEquals(false, seen.alertPending)
        assertEquals(T0 + 5 * MIN, seen.alertDueUtcMs)
        assertEquals(refused(TimerRefusal.NO_ALERT), TimerEngine.acknowledge(seen, T0 + 9 * MIN))
    }

    @Test fun turnsPomodoroPhases() {
        val first = TimerEngine.advance(running("Pomodoro"), T0 + 25 * MIN + 3 * SEC)
        assertEquals("PomodoroPhaseChanged", first.event)
        assertEquals("Break", first.timer.phase)
        assertEquals(1, first.timer.completedPomodoros)
        assertEquals(T0 + 25 * MIN, first.timer.anchorUtcMs)

        val late = TimerEngine.advance(running("Pomodoro"), T0 + 87 * MIN)
        assertEquals(3, late.timer.completedPomodoros)
        assertEquals(T0 + 85 * MIN, late.timer.anchorUtcMs)
        assertEquals(2 * MIN, late.overdueMs)
        assertSame(late.timer, TimerEngine.advance(late.timer, T0 + 87 * MIN).timer)
    }

    @Test fun treatsZeroLengthPhasesAsOneSecond() {
        val t = idleTimer.copy(mode = "Pomodoro", workMs = 0, breakMs = -5, running = true, anchorUtcMs = T0)
        val after = TimerEngine.advance(t, T0 + 3 * SEC).timer
        assertEquals("Break", after.phase)
        assertEquals(2, after.completedPomodoros)
        assertEquals(T0 + 3 * SEC, after.anchorUtcMs)
    }

    @Test fun resetsAndSetsLengths() {
        val rest = TimerEngine.advance(running("Pomodoro"), T0 + 26 * MIN).timer
        val t = body(TimerEngine.reset(rest, T0 + 27 * MIN))
        assertEquals("Work", t.phase)
        assertEquals(1, t.completedPomodoros)

        assertEquals(1000L, body(TimerEngine.setCountdown(idleTimer, T0, 1)).durationMs)
        assertEquals(86_400_000L, body(TimerEngine.setCountdown(idleTimer, T0, 1_000_000_000_000L)).durationMs)
        assertEquals(true, body(TimerEngine.setCountdown(idleTimer, T0, MIN, true)).running)
        assertEquals("Stopwatch", body(TimerEngine.setMode(running("Countdown"), T0 + MIN, "Stopwatch")).mode)
        assertEquals(
            refused(TimerRefusal.POMODORO_IN_USE),
            TimerEngine.setPomodoro(running("Pomodoro"), T0 + SEC, MIN, MIN),
        )
    }

    @Test fun saysWhetherTheActionChangedAnything() {
        assertEquals(false, (TimerEngine.setLabel(running("Countdown"), T0 + 9 * MIN, "") as TimerEdit.Ok).changed)
    }

    @Test fun neverGoesNegativeWhenTheClockGoesBack() {
        val t = running("Countdown")
        assertEquals(0L, TimerEngine.elapsedMs(t, T0 - MIN))
        assertEquals(0L, body(TimerEngine.pause(t, T0 - MIN)).accumulatedMs)
    }
}
