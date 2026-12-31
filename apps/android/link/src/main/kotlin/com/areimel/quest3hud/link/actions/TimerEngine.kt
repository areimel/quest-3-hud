// Port of packages/schema/src/timer/engine.ts, the headset's TimerEngine with the edit rules of protocol 8.
// `now` is link time in Unix ms; nothing here reads a clock or changes its input.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.docs.TimerState

private const val MIN_LENGTH_MS = Contract.TimerLimits.MIN_LENGTH_MS
private const val MAX_LENGTH_MS = Contract.TIMER_MAX_LENGTH_MS
private const val MAX_COUNT = Int.MAX_VALUE.toLong()

/** `timer` is the input itself when nothing was due. An automatic change is never stored or sent. */
data class TimerAdvance(
    val timer: TimerState,
    val changed: Boolean,
    val automatic: Boolean,
    val event: String,
    val overdueMs: Long,
)

enum class TimerRefusal(val sentence: String) {
    ALREADY_RUNNING("The timer is already running."),
    NOT_RUNNING("The timer is not running."),
    POMODORO_IN_USE("Reset the Pomodoro before changing its lengths."),
    NO_ALERT("There is no timer alert to dismiss."),
}

/** `changed` is whether the action itself altered the body, after anything due had been applied. */
sealed interface TimerEdit {
    data class Ok(val timer: TimerState, val changed: Boolean) : TimerEdit
    data class Refusal(val reason: TimerRefusal) : TimerEdit
}

object TimerEngine {
    /** Length of the countdown or current phase, never below the minimum. */
    private fun lengthMs(t: TimerState): Long {
        val stored = if (t.mode != "Pomodoro") t.durationMs else if (t.phase == "Work") t.workMs else t.breakMs
        return maxOf(stored, MIN_LENGTH_MS)
    }

    fun elapsedMs(t: TimerState, now: Long): Long {
        val sinceAnchor = if (t.running) maxOf(0L, now - t.anchorUtcMs) else 0L
        return maxOf(0L, t.accumulatedMs + sinceAnchor)
    }

    /** Time left in the countdown or Pomodoro phase; 0 for the stopwatch. */
    fun remainingMs(t: TimerState, now: Long): Long =
        if (t.mode == "Stopwatch") 0L else maxOf(0L, lengthMs(t) - elapsedMs(t, now))

    /** Elapsed share of the countdown or phase, 0 to 1; 0 for the stopwatch. */
    fun progress(t: TimerState, now: Long): Double =
        if (t.mode == "Stopwatch") 0.0 else minOf(1.0, elapsedMs(t, now).toDouble() / lengthMs(t))

    private fun addSessions(count: Int, more: Long): Int = minOf(MAX_COUNT, count + more).toInt()

    private fun flipPhase(t: TimerState, phaseEnd: Long): TimerState {
        val work = t.phase == "Work"
        return t.copy(
            completedPomodoros = if (work) addSessions(t.completedPomodoros, 1) else t.completedPomodoros,
            phase = if (work) "Break" else "Work",
            accumulatedMs = 0,
            anchorUtcMs = maxOf(0L, phaseEnd),
        )
    }

    /** Moves through every phase that has ended by `now`; also returns when the last one ended. */
    private fun advancePomodoro(timer: TimerState, firstEnd: Long, now: Long): Pair<TimerState, Long> {
        var phaseEnd = firstEnd
        var t = flipPhase(timer, phaseEnd)

        // Skip whole work+break cycles at once after a very long sleep.
        val cycle = maxOf(t.workMs, MIN_LENGTH_MS) + maxOf(t.breakMs, MIN_LENGTH_MS)
        val cycles = (now - phaseEnd) / cycle
        if (cycles > 0) {
            phaseEnd += cycles * cycle
            t = t.copy(anchorUtcMs = maxOf(0L, phaseEnd), completedPomodoros = addSessions(t.completedPomodoros, cycles))
        }

        while (now - phaseEnd >= lengthMs(t)) {
            phaseEnd += lengthMs(t)
            t = flipPhase(t, phaseEnd)
        }
        return t to phaseEnd
    }

    /** TimerEngine.Update: ends a countdown or turns Pomodoro phases that are due, and raises the alert. */
    fun advance(timer: TimerState, now: Long): TimerAdvance {
        val length = lengthMs(timer)
        if (!timer.running || timer.mode == "Stopwatch" || elapsedMs(timer, now) < length) {
            return TimerAdvance(timer, changed = false, automatic = false, event = "None", overdueMs = 0)
        }

        var finishedAt = timer.anchorUtcMs + (length - timer.accumulatedMs)
        val next: TimerState
        val event: String
        if (timer.mode == "Countdown") {
            next = timer.copy(running = false, accumulatedMs = length)
            event = "CountdownFinished"
        } else {
            val (turned, end) = advancePomodoro(timer, finishedAt, now)
            next = turned
            finishedAt = end
            event = "PomodoroPhaseChanged"
        }
        val alerted = next.copy(alertPending = true, alertDueUtcMs = maxOf(0L, finishedAt))
        return TimerAdvance(alerted, changed = true, automatic = true, event = event, overdueMs = now - finishedAt)
    }

    private fun alertCleared(t: TimerState) = t.copy(alertPending = false, alertDueUtcMs = 0)

    private fun resetAt(t: TimerState, now: Long) =
        alertCleared(t).copy(running = false, accumulatedMs = 0, anchorUtcMs = now, phase = "Work")

    private fun startAt(t: TimerState, now: Long): TimerState {
        val finished = t.mode == "Countdown" && t.accumulatedMs >= lengthMs(t)
        val from = if (finished) alertCleared(t).copy(accumulatedMs = 0) else t
        return from.copy(running = true, anchorUtcMs = now)
    }

    /** Protocol 8: advance a copy, apply one action, and say whether the action changed it. */
    private fun edit(timer: TimerState, now: Long, action: (TimerState, Long) -> Any): TimerEdit {
        val at = maxOf(0L, now)
        val current = advance(timer, at).timer
        return when (val next = action(current, at)) {
            is TimerRefusal -> TimerEdit.Refusal(next)
            else -> TimerEdit.Ok(next as TimerState, next != current)
        }
    }

    private fun length(value: Long) = value.coerceIn(MIN_LENGTH_MS, MAX_LENGTH_MS)

    /** Starts or resumes. A finished countdown starts again from full. */
    fun start(timer: TimerState, now: Long): TimerEdit =
        edit(timer, now) { t, at -> if (t.running) TimerRefusal.ALREADY_RUNNING else startAt(t, at) }

    fun pause(timer: TimerState, now: Long): TimerEdit = edit(timer, now) { t, at ->
        if (t.running) t.copy(running = false, accumulatedMs = elapsedMs(t, at)) else TimerRefusal.NOT_RUNNING
    }

    /** Stops and zeroes. `completedPomodoros` is kept. */
    fun reset(timer: TimerState, now: Long): TimerEdit = edit(timer, now, ::resetAt)

    fun setMode(timer: TimerState, now: Long, mode: String): TimerEdit =
        edit(timer, now) { t, at -> resetAt(t.copy(mode = mode), at) }

    /** A countdown of this length (clamped to the limits), full; running when `startNow`. */
    fun setCountdown(timer: TimerState, now: Long, durationMs: Long, startNow: Boolean = false): TimerEdit =
        edit(timer, now) { t, at ->
            val set = resetAt(t.copy(mode = "Countdown", durationMs = length(durationMs)), at)
            if (startNow) startAt(set, at) else set
        }

    fun setLabel(timer: TimerState, now: Long, label: String): TimerEdit =
        edit(timer, now) { t, _ -> t.copy(label = Text.flat(label, Contract.TIMER_LABEL_MAX_LENGTH)) }

    fun setPomodoro(timer: TimerState, now: Long, workMs: Long, breakMs: Long): TimerEdit =
        edit(timer, now) { t, _ ->
            if (t.mode == "Pomodoro" && (t.running || t.accumulatedMs > 0)) {
                TimerRefusal.POMODORO_IN_USE
            } else {
                t.copy(workMs = length(workMs), breakMs = length(breakMs))
            }
        }

    /** Dismisses the alert. `alertDueUtcMs` stays, as on the headset. */
    fun acknowledge(timer: TimerState, now: Long): TimerEdit = edit(timer, now) { t, _ ->
        if (t.alertPending) t.copy(alertPending = false) else TimerRefusal.NO_ALERT
    }
}
