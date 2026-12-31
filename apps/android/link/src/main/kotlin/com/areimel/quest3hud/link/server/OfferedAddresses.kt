package com.areimel.quest3hud.link.server

private const val FRESH_NS = 1_000_000_000L

/**
 * The phone's addresses that a headset may connect to, never one of mobile data. Asking Android is slow
 * and strangers cause it here, so an answer serves for a second.
 */
internal class OfferedAddresses(private val read: () -> List<String>) {
    private var known: List<String> = emptyList()
    private var readAt: Long? = null

    @Synchronized
    operator fun contains(address: String): Boolean {
        val now = System.nanoTime()
        if (readAt?.let { now - it < FRESH_NS } != true) {
            known = read()
            readAt = now
        }
        return address in known
    }
}
