package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.Contract
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SensorsTest {
    private val snapshot = SensorSnapshot(
        location = LocationReading(51.5, -0.1, null, null, null, null, null),
        battery = BatteryReading(80, true),
    )

    @Test
    fun groupsMatchTheContract() {
        assertEquals(Contract.sensorGroups, SensorGroup.entries.map { it.wire })
    }

    @Test
    fun onlyKeepsTheAskedGroups() {
        val battery = snapshot.only(setOf(SensorGroup.BATTERY, SensorGroup.STEPS))
        assertNull(battery.location)
        assertEquals(80, battery.battery?.percent)
        assertTrue(snapshot.only(emptySet()).isEmpty)
        assertEquals(false, snapshot.isEmpty)
    }

    @Test
    fun toStringNamesGroupsOnly() {
        assertEquals("SensorSnapshot(location, battery)", snapshot.toString())
        assertTrue("51.5" !in SensorsData(1, snapshot).toString())
    }
}
