package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.link.wire.SensorGroup

/** The switches before the owner has touched them: the groups that need no permission. */
val DEFAULT_SENSORS: Set<SensorGroup> = setOf(SensorGroup.HEADING, SensorGroup.BATTERY, SensorGroup.SIGNAL)

enum class LocationMode { LIVE, SLOW }

/** The sources that should run now. `location` is null when the location source is off. */
data class RunPlan(val groups: Set<SensorGroup>, val location: LocationMode?)

/**
 * A source runs when its group is wanted, its switch is on and its permission is granted. Steps are the
 * exception: they run for as long as the phone is sharing, wanted or not, and not otherwise.
 */
fun planSensors(
    wanted: Set<SensorGroup>,
    live: Boolean,
    enabled: Set<SensorGroup>,
    permitted: Set<SensorGroup>,
    sharing: Boolean,
    locationAllowed: Boolean,
): RunPlan {
    var asked = wanted - SensorGroup.STEPS
    if (sharing) asked = asked + SensorGroup.STEPS
    if (!locationAllowed) asked = asked - SensorGroup.LOCATION
    val groups = asked intersect enabled intersect permitted
    val mode = if (live) LocationMode.LIVE else LocationMode.SLOW
    return RunPlan(groups, mode.takeIf { SensorGroup.LOCATION in groups })
}

/**
 * The declination the heading may still use. It places the phone (true bearing minus magnetic), so it is
 * forgotten whenever a place may not be sent. A location that is only unsubscribed keeps it.
 */
fun keptDeclination(declination: Double?, locationAllowed: Boolean, locationOn: Boolean): Double? =
    declination.takeIf { locationAllowed && locationOn }
