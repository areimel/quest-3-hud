package com.areimel.quest3hud.link.server

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Test

class PlacesTest {
    private val gone = mutableListOf<String>()
    private val places = Places(4)

    private fun take(address: String, name: String = address) = places.take(address) { gone.add(name) }

    @Test
    fun theBusiestAddressMakesRoomWithItsOldest() {
        repeat(3) { take("a", "a$it") }
        take("b")
        assertNotNull(take("c"))
        assertEquals(listOf("a0"), gone)
        // Now a has 2, b and c 1 each: a newcomer still gets one, and then all are equal.
        assertNotNull(take("d"))
        assertEquals(listOf("a0", "a1"), gone)
        assertNull(take("e"))
        assertNull(take("a"))
    }

    @Test
    fun anAddressNeverMakesRoomForItself() {
        repeat(4) { take("a") }
        assertNull(take("a"))
        assertEquals(emptyList<String>(), gone)
    }

    @Test
    fun aReleasedPlaceIsFreeOnce() {
        val first = checkNotNull(take("a"))
        repeat(3) { take("b$it") }
        first.release()
        first.release()
        assertNotNull(take("c"))
        assertNull(take("d"))
    }
}
