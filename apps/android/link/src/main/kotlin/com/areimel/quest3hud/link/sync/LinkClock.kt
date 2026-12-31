package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import kotlin.math.abs

/** Link time on the phone (protocol 12.3). Thread-safe. */
class LinkClock(
    private val own: () -> Long,
    initialOffsetMs: Long = 0,
    private val onOffset: (Long) -> Unit = {},
) {
    private var offset = initialOffsetMs
    private var hadLinkMs = false // whether the ping before, on this connection, had `linkMs`

    /** The phone's own, unadjusted clock: what `pong` and the sensor messages carry. */
    fun ownNow(): Long = own()

    fun now(): Long = own() + offsetMs

    val offsetMs: Long get() = synchronized(this) { offset }

    @Synchronized
    fun onPing(linkMs: Long?) {
        if (linkMs == null) {
            hadLinkMs = false
            set(0)
            return
        }
        val sample = linkMs - own()
        val adopt = !hadLinkMs || abs(sample - offset) > Contract.CLOCK_OFFSET_DEADBAND_MS
        hadLinkMs = true
        if (adopt) set(sample)
    }

    /** A new link keeps the offset but takes its first sample whatever its size. */
    @Synchronized
    fun newConnection() {
        hadLinkMs = false
    }

    /** For a new pairing. */
    @Synchronized
    fun reset() {
        hadLinkMs = false
        set(0)
    }

    private fun set(value: Long) {
        if (value == offset) return
        offset = value
        onOffset(value)
    }
}
