// Sensor readings. Plain classes, so that no toString or copy can carry a location by accident.
package com.areimel.quest3hud.link.wire

enum class SensorGroup(val wire: String) {
    LOCATION("location"), HEADING("heading"), STEPS("steps"), BATTERY("battery"), SIGNAL("signal")
}

class LocationReading(
    val lat: Double, val lon: Double, val accuracyM: Double?, val altitudeM: Double?,
    val speedMps: Double?, val courseDeg: Double?, val fixMs: Long?,
)

class HeadingReading(val magneticDeg: Double?, val trueDeg: Double?, val accuracy: String?)

class StepsReading(val today: Long, val sinceMs: Long?)

class BatteryReading(val percent: Int, val charging: Boolean?)

class SignalReading(val network: String, val generation: String?, val bars: Int?)

class SensorSnapshot(
    val location: LocationReading? = null,
    val heading: HeadingReading? = null,
    val steps: StepsReading? = null,
    val battery: BatteryReading? = null,
    val signal: SignalReading? = null,
) {
    /** The readings of the given groups and no others. */
    fun only(groups: Set<SensorGroup>): SensorSnapshot = SensorSnapshot(
        location.takeIf { SensorGroup.LOCATION in groups },
        heading.takeIf { SensorGroup.HEADING in groups },
        steps.takeIf { SensorGroup.STEPS in groups },
        battery.takeIf { SensorGroup.BATTERY in groups },
        signal.takeIf { SensorGroup.SIGNAL in groups },
    )

    private val present: List<SensorGroup>
        get() = listOfNotNull(
            SensorGroup.LOCATION.takeIf { location != null },
            SensorGroup.HEADING.takeIf { heading != null },
            SensorGroup.STEPS.takeIf { steps != null },
            SensorGroup.BATTERY.takeIf { battery != null },
            SensorGroup.SIGNAL.takeIf { signal != null },
        )

    val isEmpty: Boolean get() = present.isEmpty()

    override fun toString() = "SensorSnapshot(${present.joinToString { it.wire }})"
}

interface PhoneSensors {
    /** An empty set means none is wanted. */
    fun want(groups: Set<SensorGroup>, live: Boolean)
    fun snapshot(): SensorSnapshot
}
