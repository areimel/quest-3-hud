// Port of packages/schema/src/timer/{view,alertText}.ts: what the timer says at one moment.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.TimerState

data class TimerAlert(val title: String, val message: String) {
    override fun toString() = "TimerAlert"
}

data class TimerView(
    val mode: String,
    val phase: String,
    val running: Boolean,
    val elapsedMs: Long,
    /** 0 for the stopwatch. */
    val remainingMs: Long,
    /** The headset's clock reading: time left, or time elapsed on the stopwatch. */
    val time: String,
    /** 0 to 1; 0 for the stopwatch. */
    val progress: Double,
    val completedPomodoros: Int,
    val alertPending: Boolean,
    /** How long ago the pending alert fell due; 0 without one. */
    val overdueMs: Long,
    /** The mode, and the phase or state where it matters. */
    val caption: String,
    /** Completed work sessions or the countdown's name; empty when there is none. */
    val detail: String,
    /** `Start`, `Pause` or `Resume`. */
    val primaryLabel: String,
    /** A running countdown is about to end. */
    val urgent: Boolean,
    val canReset: Boolean,
    /** An untouched countdown, whose length can be changed without losing anything. */
    val canSetLength: Boolean,
    /** The countdown length, e.g. "5 min". */
    val length: String,
    val alert: TimerAlert?,
) {
    override fun toString() = "TimerView"

    companion object {
        /** The view at `now`. Anything that has ended by then is shown as ended; nothing is to be stored. */
        fun of(stored: TimerState, now: Long): TimerView {
            val t = TimerEngine.advance(stored, now).timer
            val countdown = t.mode == "Countdown"
            val pomodoro = t.mode == "Pomodoro"
            val untouched = !t.running && t.accumulatedMs == 0L
            val remaining = TimerEngine.remainingMs(t, now)
            val finished = countdown && !t.running && !untouched && remaining == 0L
            val urgent = countdown && t.running && remaining < Contract.TimerLimits.URGENT_MS
            val caption = when {
                pomodoro -> if (t.phase == "Work") "Pomodoro, work" else "Pomodoro, break"
                !countdown -> "Stopwatch"
                finished -> "Countdown, done"
                urgent -> "Countdown, ending"
                else -> "Countdown"
            }
            val detail = when {
                pomodoro && t.completedPomodoros > 0 -> "${t.completedPomodoros} done"
                countdown -> t.label
                else -> ""
            }
            return TimerView(
                mode = t.mode,
                phase = t.phase,
                running = t.running,
                elapsedMs = TimerEngine.elapsedMs(t, now),
                remainingMs = remaining,
                time = displayTime(t, now),
                progress = TimerEngine.progress(t, now),
                completedPomodoros = t.completedPomodoros,
                alertPending = t.alertPending,
                overdueMs = if (t.alertPending) maxOf(0L, now - t.alertDueUtcMs) else 0L,
                caption = caption,
                detail = detail,
                primaryLabel = if (t.running) "Pause" else if (untouched || finished) "Start" else "Resume",
                urgent = urgent,
                canReset = !untouched || (pomodoro && t.phase == "Break"),
                canSetLength = countdown && untouched,
                length = formatLength(t.durationMs),
                alert = if (t.alertPending) alertText(t, now) else null,
            )
        }

        /** "MM:SS" under an hour, otherwise "H:MM:SS". Rounds down to whole seconds. */
        fun formatClock(ms: Long): String {
            val total = maxOf(0L, ms) / 1000
            val hours = total / 3600
            val clock = "${two(total / 60 % 60)}:${two(total % 60)}"
            return if (hours == 0L) clock else "$hours:$clock"
        }

        private fun two(value: Long) = value.toString().padStart(2, '0')

        /** "5 min" for whole minutes, otherwise a clock reading. */
        fun formatLength(ms: Long): String = if (ms % 60000 == 0L) "${ms / 60000} min" else formatClock(ms)

        /** Remaining time (rounded up) or stopwatch elapsed time (rounded down). */
        fun displayTime(timer: TimerState, now: Long): String =
            if (timer.mode == "Stopwatch") {
                formatClock(TimerEngine.elapsedMs(timer, now))
            } else {
                formatClock((TimerEngine.remainingMs(timer, now) + 999) / 1000 * 1000)
            }

        fun ago(ms: Long): String {
            val seconds = ms / 1000
            if (seconds < 60) return "$seconds s ago"
            val minutes = seconds / 60
            return if (minutes < 60) "$minutes min ago" else "${minutes / 60} h ${minutes % 60} min ago"
        }

        /** For a timer whose alert is pending (pass the body returned by `advance`). */
        fun alertText(timer: TimerState, now: Long): TimerAlert {
            val late = now - timer.alertDueUtcMs
            val overdue = late > Contract.TimerLimits.OVERDUE_AFTER_MS
            if (timer.mode == "Pomodoro") {
                val next = if (timer.phase == "Break") "Break time" else "Back to work"
                return if (overdue) TimerAlert("Pomodoro overdue", "$next - ${ago(late)}") else TimerAlert("Pomodoro", next)
            }
            if (overdue) {
                val ended = if (timer.label.isEmpty()) "Ended " else "${timer.label} ended "
                return TimerAlert("Timer overdue", ended + ago(late))
            }
            return TimerAlert("Timer", timer.label.ifEmpty { "Time's up" })
        }
    }
}
