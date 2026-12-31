package com.areimel.quest3hud.phone.sensors

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class DeclinationTest {
    @Test
    fun isKeptOnlyWhileAPlaceMayBeSent() {
        assertEquals(3.5, keptDeclination(3.5, locationAllowed = true, locationOn = true))
        assertNull(keptDeclination(3.5, locationAllowed = false, locationOn = true))
        assertNull(keptDeclination(3.5, locationAllowed = true, locationOn = false))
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
