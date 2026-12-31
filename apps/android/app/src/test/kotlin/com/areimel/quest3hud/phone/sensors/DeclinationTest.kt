package com.areimel.quest3hud.phone.sensors

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class DeclinationTest {
    @Test
    fun isKeptOnlyWhileAPlaceMayBeSent() {
        assertEquals(3.5, kept())
        assertNull(kept(allowed = false))
        assertNull(kept(on = false))
    }

    private fun kept(allowed: Boolean = true, on: Boolean = true, permitted: Boolean = true, sharing: Boolean = true) =
        keptDeclination(3.5, allowed, on, permitted, sharing)

    @Test
    fun goesWithTheLocationPermission() {
        assertNull(kept(permitted = false))
    }

    @Test
    fun goesWhenSharingStops() {
        assertNull(kept(sharing = false))
    }

    @Test
    fun withoutItOnlyTheMagneticBearingIsSent() {
        val with = headingReading(100.0, 3.5, "high")
        assertEquals(103.5, with.trueDeg)
        val without = headingReading(with.magneticDeg, null, with.accuracy)
        assertEquals(100.0, without.magneticDeg)
        assertNull(without.trueDeg)
        assertEquals("high", without.accuracy)
    }
}
