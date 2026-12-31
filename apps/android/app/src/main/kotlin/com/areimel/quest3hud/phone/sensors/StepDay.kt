package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.link.wire.StepsReading
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

/** `day` is a `LocalDate` epoch day; a null `lastTotal` means the next total is a new starting point. */
data class StepState(val day: Long, val count: Long, val lastTotal: Long?, val sinceMs: Long)

interface StepStore {
    fun load(): StepState?
    fun save(state: StepState)
}

/**
 * Turns the step counter's total since boot into "steps counted today while sharing was on".
 * Not thread-safe: the controller calls it under its own lock.
 */
class StepDay(private val store: StepStore, private val now: () -> Long, private val zone: () -> ZoneId) {
    private var state = store.load()
    private var counting = false

    /** The counter is registered again. What it gained while it was off is not counted. */
    fun start(registered: Boolean = true) {
        counting = false
        val today = today()
        save(today.copy(lastTotal = null))
        counting = registered
    }

    fun stop() {
        counting = false
    }

    fun add(total: Long) {
        if (!counting) return
        val today = today()
        // A total that went down is a restarted phone: nothing to add, only a new starting point.
        val gained = today.lastTotal?.let { total - it }?.coerceAtLeast(0) ?: 0
        save(today.copy(count = today.count + gained, lastTotal = total))
    }

    /** Null while nothing counts: without a counter the steps are unknown, not 0. */
    fun reading(): StepsReading? {
        if (!counting) return null
        val today = today()
        return StepsReading(today.count, today.sinceMs)
    }

    /**
     * The state for today, started again at local midnight. A date one day back (travel west, a clock put
     * right) keeps the count; further back the held day was wrong, and it starts again.
     */
    private fun today(): StepState {
        val time = now()
        val zone = zone()
        val day = Instant.ofEpochMilli(time).atZone(zone).toLocalDate().toEpochDay()
        val held = state
        if (held != null && (held.day == day || held.day == day + 1)) return held
        // Counting through midnight, today's count began then; otherwise it begins now.
        val since = if (counting) {
            LocalDate.ofEpochDay(day).atStartOfDay(zone).toInstant().toEpochMilli()
        } else {
            time
        }
        return StepState(day, 0, held?.lastTotal, since).also(::save)
    }

    private fun save(next: StepState) {
        if (next == state) return
        state = next
        store.save(next)
    }
}
