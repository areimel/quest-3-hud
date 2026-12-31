// One engine edit on the stored timer, after packages/core/src/ops/timer.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused

/** Saves only what the action itself changed, never an automatic change on its own. */
internal fun Documents.editTimer(now: Long, action: (TimerState, Long) -> TimerEdit): TimerState = exclusive {
    val stored = readTimer()
    when (val result = action(stored, now)) {
        is TimerEdit.Refusal -> throw Refused(result.reason.sentence)
        is TimerEdit.Ok -> if (result.changed) result.timer.also { put(TIMER_ID, it) } else stored
    }
}

private const val MIN_SECONDS = Contract.TimerLimits.MIN_LENGTH_MS / 1000
private const val MAX_SECONDS = Contract.TIMER_MAX_LENGTH_MS / 1000

internal fun badLength(): Refused =
    Refused("Give $MIN_SECONDS to $MAX_SECONDS seconds, or a length such as \"5m\", \"25:00\" or \"1h30m\"")

internal fun requireLength(durationMs: Long) {
    if (durationMs !in Contract.TimerLimits.MIN_LENGTH_MS..Contract.TIMER_MAX_LENGTH_MS) throw badLength()
}

private val CLOCK = Regex("(?:([0-9]+):([0-5][0-9])|([0-9]+)):([0-5][0-9])")
private val UNITS = Regex("(?:([0-9]+)\\s*h)?\\s*(?:([0-9]+)\\s*m(?:in)?)?\\s*(?:([0-9]+)\\s*s)?")

/** Milliseconds of "90" (seconds), "5m", "1h30m", "45 s", "25:00" or "1:30:00"; null when it is none. */
internal fun parseDuration(text: String): Long? {
    val value = text.trim().lowercase()
    if (value.isEmpty()) return null
    // Capped, so that a huge number stays out of range instead of overflowing.
    fun count(digits: String) = if (digits.isEmpty()) 0L else minOf(digits.toLongOrNull() ?: Long.MAX_VALUE, 1_000_000_000L)
    if (value.all { it in '0'..'9' }) return count(value) * 1000
    CLOCK.matchEntire(value)?.destructured?.let { (hours, minutes, minutesOnly, seconds) ->
        return ((count(hours) * 60 + count(minutes.ifEmpty { minutesOnly })) * 60 + count(seconds)) * 1000
    }
    val (hours, minutes, seconds) = UNITS.matchEntire(value)?.destructured ?: return null
    return ((count(hours) * 60 + count(minutes)) * 60 + count(seconds)) * 1000
}
