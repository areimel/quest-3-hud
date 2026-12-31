// The cases of packages/schema/tests/timer/view.test.ts.
package com.areimel.quest3hud.link.actions

import org.junit.Assert.assertEquals
import org.junit.Test

private const val T0 = 1_700_000_000_000L
private const val MIN = 60_000L

private fun running(mode: String) = idleTimer.copy(mode = mode, running = true, anchorUtcMs = T0)

class TimerViewTest {
    @Test fun formatsClocks() {
        assertEquals(
            listOf("00:00", "00:00", "00:59", "59:59", "1:00:00"),
            listOf(0L, -5000L, 59_999L, 60 * MIN - 1, 60 * MIN).map(TimerView::formatClock),
        )
        val t = running("Countdown").copy(durationMs = MIN)
        assertEquals(
            listOf("01:00", "01:00", "00:59", "00:01", "00:00"),
            listOf(1L, 800L, 1000L, MIN - 1, MIN).map { TimerView.displayTime(t, T0 + it) },
        )
        assertEquals("1:30:00", TimerView.displayTime(running("Stopwatch"), T0 + 90 * MIN + 999))
        assertEquals("5 min", TimerView.formatLength(5 * MIN))
        assertEquals("01:30", TimerView.formatLength(90_000))
    }

    @Test fun offersTheControlsThatFit() {
        val idle = TimerView.of(idleTimer, T0)
        assertEquals("Start", idle.primaryLabel)
        assertEquals("05:00", idle.time)
        assertEquals(true, idle.canSetLength)
        assertEquals(false, idle.canReset)
        assertEquals(0.2, TimerView.of(running("Countdown"), T0 + MIN).progress, 1e-9)
        assertEquals("Resume", TimerView.of(idleTimer.copy(accumulatedMs = MIN), T0).primaryLabel)
    }

    @Test fun marksAnEndingAndAFinishedCountdown() {
        val t = running("Countdown").copy(label = "Glue")
        val ending = TimerView.of(t, T0 + 5 * MIN - 9000)
        assertEquals("Countdown, ending", ending.caption)
        assertEquals("Glue", ending.detail)
        val done = TimerView.of(t, T0 + 6 * MIN)
        assertEquals("Countdown, done", done.caption)
        assertEquals(MIN, done.overdueMs)
        assertEquals("Start", done.primaryLabel)
        assertEquals(TimerAlert("Timer overdue", "Glue ended 1 min ago"), done.alert)
    }

    @Test fun describesPomodoroAndAlerts() {
        val t = running("Pomodoro")
        assertEquals("Pomodoro, work", TimerView.of(t, T0).caption)
        val rest = TimerView.of(t, T0 + 25 * MIN)
        assertEquals("Pomodoro, break", rest.caption)
        assertEquals("1 done", rest.detail)
        assertEquals(TimerAlert("Pomodoro", "Break time"), rest.alert)
        assertEquals("1 h 5 min ago", TimerView.ago(65 * MIN))
    }
}
