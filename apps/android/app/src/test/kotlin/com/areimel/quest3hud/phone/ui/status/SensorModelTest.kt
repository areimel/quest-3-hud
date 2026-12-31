package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LocationReading
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.link.wire.SignalReading
import com.areimel.quest3hud.link.wire.StepsReading
import com.areimel.quest3hud.phone.R
import org.junit.Assert.assertEquals
import org.junit.Test

class SensorModelTest {
    private fun held(fine: Boolean = false, coarse: Boolean = false, steps: Boolean = false) =
        Permissions(fine, coarse, steps, notifications = true)

    @Test
    fun coversEveryPermissionState() {
        val location = SensorGroup.LOCATION
        assertEquals(PermissionState.OK, permissionState(location, held(fine = true), emptySet()))
        assertEquals(PermissionState.APPROXIMATE, permissionState(location, held(coarse = true), emptySet()))
        assertEquals(PermissionState.MISSING, permissionState(location, held(), emptySet()))
        assertEquals(PermissionState.BLOCKED, permissionState(location, held(), setOf(location)))
        assertEquals(PermissionState.MISSING, permissionState(SensorGroup.STEPS, held(), emptySet()))
        assertEquals(PermissionState.OK, permissionState(SensorGroup.STEPS, held(steps = true), emptySet()))
        assertEquals(PermissionState.OK, permissionState(SensorGroup.HEADING, held(), emptySet()))
    }

    /** A dismissed system dialog looks the same as a refusal for good, so asking again stays possible. */
    @Test
    fun aBlockedPermissionCanStillBeAsked() {
        assertEquals(
            listOf(PermissionButton.ALLOW, PermissionButton.SETTINGS),
            permissionButtons(PermissionState.BLOCKED),
        )
    }

    @Test
    fun saysWhetherTheHeadsetUsesEachGroup() {
        val rows = sensorRows(
            enabled = setOf(SensorGroup.HEADING),
            wanted = setOf(SensorGroup.HEADING, SensorGroup.STEPS),
            readings = SensorSnapshot(),
            held = held(),
            blocked = emptySet(),
            timeOfDay = { "" },
        ).associateBy { it.group }
        assertEquals(R.string.status_used, rows.getValue(SensorGroup.HEADING).usage.id)
        assertEquals(R.string.status_asked_but_off, rows.getValue(SensorGroup.STEPS).usage.id)
        assertEquals(R.string.status_not_needed, rows.getValue(SensorGroup.BATTERY).usage.id)
        assertEquals(R.string.status_reading_off, rows.getValue(SensorGroup.STEPS).reading.single().id)
        assertEquals(PermissionState.OK, rows.getValue(SensorGroup.LOCATION).permission)
    }

    private fun ids(group: SensorGroup, snapshot: SensorSnapshot) = reading(group, snapshot) { "08:00" }.map { it.id }

    @Test
    fun wordsReadingsWithMissingFields() {
        for (group in SensorGroup.entries) {
            assertEquals(listOf(R.string.status_reading_none), ids(group, SensorSnapshot()))
        }
        val unknown = SensorSnapshot().withUnknown(SensorGroup.entries.toSet())
        assertEquals(listOf(R.string.status_location_none), ids(SensorGroup.LOCATION, unknown))
        assertEquals(listOf(R.string.status_heading_none), ids(SensorGroup.HEADING, unknown))
        assertEquals(listOf(R.string.status_steps_none), ids(SensorGroup.STEPS, unknown))
        assertEquals(listOf(R.string.status_battery_none), ids(SensorGroup.BATTERY, unknown))
        assertEquals(listOf(R.string.status_signal_unknown), ids(SensorGroup.SIGNAL, unknown))
    }

    @Test
    fun wordsPartialAndFullReadings() {
        val partial = SensorSnapshot(
            location = LocationReading(1.0, 2.0, null, null, 10.0, null, null),
            heading = HeadingReading(359.6, null, "low"),
            steps = StepsReading(12, 0),
            battery = BatteryReading(80, true),
            signal = SignalReading("cell", "5g", 3),
        )
        assertEquals(
            listOf(R.string.status_location_position, R.string.status_location_speed),
            ids(SensorGroup.LOCATION, partial),
        )
        assertEquals(
            listOf(UiText(R.string.status_heading_magnetic, 0), UiText(R.string.status_heading_poor)),
            reading(SensorGroup.HEADING, partial) { "" },
        )
        assertEquals(
            listOf(UiText(R.string.status_steps_count, 12L), UiText(R.string.status_steps_since, "08:00")),
            reading(SensorGroup.STEPS, partial) { "08:00" },
        )
        assertEquals(
            listOf(R.string.status_battery_percent, R.string.status_battery_charging),
            ids(SensorGroup.BATTERY, partial),
        )
        assertEquals(
            listOf(R.string.status_signal_cell, R.string.status_signal_generation, R.string.status_signal_bars),
            ids(SensorGroup.SIGNAL, partial),
        )
    }
}
