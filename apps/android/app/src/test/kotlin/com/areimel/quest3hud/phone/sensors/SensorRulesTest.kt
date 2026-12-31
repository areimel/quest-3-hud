package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorGroup.BATTERY
import com.areimel.quest3hud.link.wire.SensorGroup.HEADING
import com.areimel.quest3hud.link.wire.SensorGroup.LOCATION
import com.areimel.quest3hud.link.wire.SensorGroup.STEPS
import com.areimel.quest3hud.phone.NetworkKind
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SensorRulesTest {
    private val all = SensorGroup.entries.toSet()

    private fun plan(
        wanted: Set<SensorGroup> = emptySet(),
        live: Boolean = true,
        enabled: Set<SensorGroup> = all,
        permitted: Set<SensorGroup> = all,
        sharing: Boolean = true,
        allowed: Boolean = true,
    ) = planSensors(wanted, live, enabled, permitted, sharing, allowed)

    @Test
    fun runsOnlyWhatIsWantedSwitchedOnAndPermitted() {
        val plan = plan(
            wanted = setOf(LOCATION, HEADING, BATTERY),
            enabled = setOf(LOCATION, HEADING),
            permitted = setOf(HEADING, BATTERY),
        )
        assertEquals(setOf(HEADING), plan.groups)
        assertEquals(null, plan.location)
    }

    @Test
    fun stepsFollowSharingAndNotTheSubscription() {
        assertEquals(setOf(STEPS), plan().groups)
        assertEquals(emptySet<SensorGroup>(), plan(wanted = setOf(STEPS), sharing = false).groups)
        assertEquals(emptySet<SensorGroup>(), plan(enabled = all - STEPS).groups)
    }

    @Test
    fun picksTheLocationRate() {
        assertEquals(LocationMode.LIVE, plan(wanted = setOf(LOCATION)).location)
        assertEquals(LocationMode.SLOW, plan(wanted = setOf(LOCATION), live = false).location)
    }

    @Test
    fun locationThatMayNotBeSharedDoesNotRun() {
        val plan = plan(wanted = setOf(LOCATION), allowed = false)
        assertFalse(LOCATION in plan.groups)
        assertEquals(null, plan.location)
    }

    @Test
    fun locationNeedsOurHotspotOrTheSetting() {
        assertTrue(locationSharingAllowed(NetworkKind.HOTSPOT, false))
        assertFalse(locationSharingAllowed(NetworkKind.WIFI, false))
        assertFalse(locationSharingAllowed(NetworkKind.NONE, false))
        assertTrue(locationSharingAllowed(NetworkKind.WIFI, true))
    }

    @Test
    fun defaultsNeedNoPermission() {
        assertFalse(LOCATION in DEFAULT_SENSORS)
        assertFalse(STEPS in DEFAULT_SENSORS)
        assertEquals(3, DEFAULT_SENSORS.size)
    }

    @Test
    fun nothingRunsWhileNotSharing() {
        val plan = plan(wanted = all, sharing = false)
        assertEquals(emptySet<SensorGroup>(), plan.groups)
        assertEquals(null, plan.location)
    }
}
