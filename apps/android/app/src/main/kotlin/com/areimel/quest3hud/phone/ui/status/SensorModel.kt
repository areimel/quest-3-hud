package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.phone.R
import kotlin.math.roundToInt

/** Which permissions the app holds. Notifications count as held before Android 13. */
data class Permissions(
    val fineLocation: Boolean,
    val coarseLocation: Boolean,
    val steps: Boolean,
    val notifications: Boolean,
) {
    val location: Boolean get() = fineLocation || coarseLocation

    fun allows(group: SensorGroup): Boolean = when (group) {
        SensorGroup.LOCATION -> location
        SensorGroup.STEPS -> steps
        SensorGroup.HEADING, SensorGroup.BATTERY, SensorGroup.SIGNAL -> true
    }
}

/** MISSING: can be asked. BLOCKED: refused for good, so only the app settings can grant it. */
enum class PermissionState { OK, APPROXIMATE, MISSING, BLOCKED }

fun permissionState(group: SensorGroup, held: Permissions, blocked: Set<SensorGroup>): PermissionState = when {
    !held.allows(group) -> if (group in blocked) PermissionState.BLOCKED else PermissionState.MISSING
    group == SensorGroup.LOCATION && !held.fineLocation -> PermissionState.APPROXIMATE
    else -> PermissionState.OK
}

enum class PermissionButton { ALLOW, SETTINGS }

/** BLOCKED keeps ALLOW: a system dialog that was only dismissed gives the same answer as a refusal for good. */

fun permissionButtons(state: PermissionState): List<PermissionButton> = when (state) {
    PermissionState.OK, PermissionState.APPROXIMATE -> emptyList()
    PermissionState.MISSING -> listOf(PermissionButton.ALLOW)
    PermissionState.BLOCKED -> listOf(PermissionButton.ALLOW, PermissionButton.SETTINGS)
}

data class SensorRow(
    val group: SensorGroup,
    val title: UiText,
    val checked: Boolean,
    val reading: List<UiText>,
    val usage: UiText,
    /** Only for a switch that is on. */
    val permission: PermissionState,
)

/** `timeOfDay` formats a phone-clock time for the step count. */
fun sensorRows(
    enabled: Set<SensorGroup>,
    wanted: Set<SensorGroup>,
    readings: SensorSnapshot,
    held: Permissions,
    blocked: Set<SensorGroup>,
    timeOfDay: (Long) -> String,
): List<SensorRow> = SensorGroup.entries.map { group ->
    val on = group in enabled
    val state = permissionState(group, held, blocked)
    SensorRow(
        group = group,
        title = UiText(title(group)),
        checked = on,
        reading = if (on) reading(group, readings, timeOfDay) else listOf(UiText(R.string.status_reading_off)),
        usage = UiText(
            when {
                group !in wanted -> R.string.status_not_needed
                on -> R.string.status_used
                else -> R.string.status_asked_but_off
            },
        ),
        // A refusal shows although the switch stayed off.
        permission = if (on || state == PermissionState.BLOCKED) state else PermissionState.OK,
    )
}

private fun title(group: SensorGroup) = when (group) {
    SensorGroup.LOCATION -> R.string.status_group_location
    SensorGroup.HEADING -> R.string.status_group_heading
    SensorGroup.STEPS -> R.string.status_group_steps
    SensorGroup.BATTERY -> R.string.status_group_battery
    SensorGroup.SIGNAL -> R.string.status_group_signal
}

/** The latest reading in words; never empty. */
fun reading(group: SensorGroup, readings: SensorSnapshot, timeOfDay: (Long) -> String): List<UiText> {
    val none = listOf(UiText(R.string.status_reading_none))
    return when (group) {
        SensorGroup.LOCATION -> readings.location?.let { l ->
            if (l.lat == null || l.lon == null) {
                listOf(UiText(R.string.status_location_none))
            } else {
                listOfNotNull(
                    UiText(R.string.status_location_position, l.lat!!, l.lon!!),
                    l.accuracyM?.let { UiText(R.string.status_location_accuracy, it.roundToInt()) },
                    l.altitudeM?.let { UiText(R.string.status_location_altitude, it.roundToInt()) },
                    l.speedMps?.let { UiText(R.string.status_location_speed, it * 3.6) },
                )
            }
        }
        SensorGroup.HEADING -> readings.heading?.let { h ->
            val direction = h.trueDeg?.let { UiText(R.string.status_heading_true, degrees(it)) }
                ?: h.magneticDeg?.let { UiText(R.string.status_heading_magnetic, degrees(it)) }
            if (direction == null) {
                listOf(UiText(R.string.status_heading_none))
            } else {
                listOfNotNull(direction, UiText(R.string.status_heading_poor).takeIf { h.accuracy == "low" })
            }
        }
        SensorGroup.STEPS -> readings.steps?.let { s ->
            val today = s.today
            if (today == null) {
                listOf(UiText(R.string.status_steps_none))
            } else {
                listOfNotNull(
                    UiText(R.string.status_steps_count, today),
                    s.sinceMs?.let { UiText(R.string.status_steps_since, timeOfDay(it)) },
                )
            }
        }
        SensorGroup.BATTERY -> readings.battery?.let { b ->
            val percent = b.percent
            listOfNotNull(
                percent?.let { UiText(R.string.status_battery_percent, it) } ?: UiText(R.string.status_battery_none),
                UiText(R.string.status_battery_charging).takeIf { b.charging == true },
            )
        }
        SensorGroup.SIGNAL -> readings.signal?.let { s ->
            val network = when (s.network) {
                "none" -> R.string.status_signal_none
                "wifi" -> R.string.status_signal_wifi
                "cell" -> R.string.status_signal_cell
                else -> R.string.status_signal_unknown
            }
            listOfNotNull(
                UiText(network),
                s.generation?.let { UiText(R.string.status_signal_generation, it.uppercase()) },
                s.bars?.let { UiText(R.string.status_signal_bars, it) },
            )
        }
    } ?: none
}

/** Whole degrees, 0 to 359. */
private fun degrees(value: Double): Int = value.roundToInt().mod(360)
