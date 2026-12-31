// A fixed number of places, shared out so that one address cannot keep the others away.
package com.areimel.quest3hud.link.server

/** A headset says hello within a few round trips of connecting. */
private const val SILENT_GRACE_MS = 2000L

/** Then it may be making a key from a typed code, which is slow. */
private const val GREETED_GRACE_MS = 10_000L

/** @param now a monotonic clock */
internal class Places(private val limit: Int, private val now: () -> Long = { System.nanoTime() / 1_000_000 }) {
    inner class Place(val address: String, val evicted: () -> Unit) {
        internal var graceEnds = now() + SILENT_GRACE_MS

        /** It said a proper `hello`. */
        fun greeted() = synchronized(held) { graceEnds = now() + GREETED_GRACE_MS }

        /** False when it had no place any more: it was released before, or evicted. */
        fun release(): Boolean = synchronized(held) { held.remove(this) }
    }

    /** Oldest first. */
    private val held = LinkedHashSet<Place>()

    /**
     * Null when there is no place. When all are taken, the address that has most gives up its oldest,
     * if that still leaves it as many as the newcomer's address then has. Otherwise the oldest goes that
     * has had time enough to prove itself. [evicted] is called for the one that goes.
     */
    fun take(address: String, evicted: () -> Unit): Place? {
        val place = Place(address, evicted)
        var gone: Place? = null
        synchronized(held) {
            if (held.size >= limit) {
                gone = oldestOfTheBusiest(address) ?: oldestPastItsGrace() ?: return null
                held.remove(gone)
            }
            held.add(place)
        }
        gone?.evicted?.invoke()
        return place
    }

    private fun oldestPastItsGrace(): Place? = now().let { at -> held.firstOrNull { at >= it.graceEnds } }

    private fun oldestOfTheBusiest(newcomer: String): Place? {
        val counts = held.groupingBy { it.address }.eachCount()
        val (address, count) = counts.maxByOrNull { it.value } ?: return null
        return if (count > (counts[newcomer] ?: 0) + 1) held.first { it.address == address } else null
    }
}
