// A fixed number of places, shared out so that one address cannot keep the others away.
package com.areimel.quest3hud.link.server

internal class Places(private val limit: Int) {
    /** Releasing twice is harmless. */
    inner class Place(val address: String, val evicted: () -> Unit) {
        fun release() {
            synchronized(held) { held.remove(this) }
        }
    }

    /** Oldest first. */
    private val held = LinkedHashSet<Place>()

    /**
     * Null when there is no place. When all are taken, the address that has most gives up its oldest,
     * if that still leaves it as many as the newcomer's address then has; [evicted] is called for that one.
     */
    fun take(address: String, evicted: () -> Unit): Place? {
        val place = Place(address, evicted)
        var gone: Place? = null
        synchronized(held) {
            if (held.size >= limit) {
                gone = oldestOfTheBusiest(address) ?: return null
                held.remove(gone)
            }
            held.add(place)
        }
        gone?.evicted?.invoke()
        return place
    }

    private fun oldestOfTheBusiest(newcomer: String): Place? {
        val counts = held.groupingBy { it.address }.eachCount()
        val (address, count) = counts.maxByOrNull { it.value } ?: return null
        return if (count > (counts[newcomer] ?: 0) + 1) held.first { it.address == address } else null
    }
}
