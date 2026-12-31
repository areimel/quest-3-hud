package com.areimel.quest3hud.phone.service

import android.content.pm.ServiceInfo
import com.areimel.quest3hud.link.wire.SensorGroup
import org.junit.Assert.assertEquals
import org.junit.Test

class SharingStatusTest {
    private val device = ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE
    private val all = SensorGroup.entries.toSet()

    @Test
    fun locationTypeNeedsSwitchAndPermission() {
        assertEquals(device or ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION, serviceTypes(true, true))
        assertEquals(device, serviceTypes(true, false))
        assertEquals(device, serviceTypes(false, true))
    }

    private fun text(connected: Boolean, wanted: Set<SensorGroup>, enabled: Set<SensorGroup>) = notificationText(
        sharedGroups(connected, wanted, enabled) { it != SensorGroup.STEPS },
        name = { it.wire },
        ready = "Ready",
        sharing = { "Sharing $it" },
    )

    @Test
    fun theTextNamesWhatIsShared() {
        assertEquals("Ready", text(false, all, all))
        assertEquals("Ready", text(true, emptySet(), all))
        assertEquals("Sharing location, heading", text(true, all, setOf(SensorGroup.HEADING, SensorGroup.LOCATION)))
        assertEquals("Sharing battery", text(true, setOf(SensorGroup.BATTERY, SensorGroup.STEPS), all))
    }
}
