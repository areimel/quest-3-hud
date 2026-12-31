// The sensors.data message (protocol 12.5): written by the phone, read here for the vectors and for the
// headset. Ranges and enum values come from Contract.sensorFields, never from this file.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flagOrNull
import com.areimel.quest3hud.link.contract.numberOrNull
import com.areimel.quest3hud.link.contract.objOrNull
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.contract.wholeOrNull
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

object SensorCodec {
    private const val TYPE = "sensors.data"
    private const val LOCATION = "location"
    private const val HEADING = "heading"
    private const val STEPS = "steps"
    private const val BATTERY = "battery"
    private const val SIGNAL = "signal"

    /** The message as JSON. A value that is NaN, infinite or outside its range is left out, never cut to fit. */
    fun write(data: SensorsData): JsonObject {
        require(data.atMs >= 0) { "sensors.data atMs is negative" }
        val fields = linkedMapOf<String, JsonElement>(
            "type" to JsonPrimitive(TYPE),
            "v" to JsonPrimitive(Contract.SENSOR_DATA_VERSION),
            "atMs" to JsonPrimitive(data.atMs),
        )
        val snapshot = data.snapshot
        snapshot.location?.let { fields[LOCATION] = location(it, data.atMs) }
        snapshot.heading?.let { fields[HEADING] = heading(it) }
        snapshot.steps?.let { fields[STEPS] = steps(it) }
        snapshot.battery?.let { fields[BATTERY] = battery(it) }
        snapshot.signal?.let { fields[SIGNAL] = signal(it) }
        return JsonObject(fields)
    }

    /** Null when the headset would drop the message: a bad field, a bad version or time, or no `sensors.data` type. */
    fun parse(json: JsonObject): SensorsData? = try {
        parseChecked(json)
    } catch (e: BadField) {
        null
    }

    private fun parseChecked(json: JsonObject): SensorsData? {
        if (json.textOrNull("type") != TYPE) return null
        if (json.whole("v") != Contract.SENSOR_DATA_VERSION.toLong()) return null
        val atMs = json.whole("atMs")
        if (atMs < 0) return null
        val snapshot = SensorSnapshot(
            location = json.objOrNull(LOCATION)?.let { parseLocation(it) },
            heading = json.objOrNull(HEADING)?.let { parseHeading(it) },
            steps = json.objOrNull(STEPS)?.let { parseSteps(it) },
            battery = json.objOrNull(BATTERY)?.let { parseBattery(it) },
            signal = json.objOrNull(SIGNAL)?.let { parseSignal(it) },
        )
        return SensorsData(atMs, snapshot)
    }

    // ---- writing ----

    private fun location(reading: LocationReading, atMs: Long): JsonObject {
        val fields = linkedMapOf<String, JsonElement>()
        val lat = numberField(LOCATION, "lat", reading.lat)
        val lon = numberField(LOCATION, "lon", reading.lon)
        if (lat != null && lon != null) {
            fields["lat"] = lat
            fields["lon"] = lon
        }
        putIfKnown(fields, "accuracyM", numberField(LOCATION, "accuracyM", reading.accuracyM))
        putIfKnown(fields, "altitudeM", numberField(LOCATION, "altitudeM", reading.altitudeM))
        putIfKnown(fields, "fixMs", wholeField(LOCATION, "fixMs", reading.fixMs))
        // Speed and course are left out once the fix is too old to trust (12.5). A fix with no time is kept.
        val stale = reading.fixMs != null && atMs - reading.fixMs > Contract.SENSOR_MOTION_MAX_AGE_MS
        if (!stale) {
            putIfKnown(fields, "speedMps", numberField(LOCATION, "speedMps", reading.speedMps))
            putIfKnown(fields, "courseDeg", numberField(LOCATION, "courseDeg", reading.courseDeg))
        }
        return JsonObject(fields)
    }

    private fun heading(reading: HeadingReading): JsonObject {
        val fields = linkedMapOf<String, JsonElement>()
        putIfKnown(fields, "magneticDeg", numberField(HEADING, "magneticDeg", reading.magneticDeg))
        putIfKnown(fields, "trueDeg", numberField(HEADING, "trueDeg", reading.trueDeg))
        putIfKnown(fields, "accuracy", choiceField(HEADING, "accuracy", reading.accuracy))
        return JsonObject(fields)
    }

    private fun steps(reading: StepsReading): JsonObject {
        val fields = linkedMapOf<String, JsonElement>()
        putIfKnown(fields, "today", wholeField(STEPS, "today", reading.today))
        putIfKnown(fields, "sinceMs", wholeField(STEPS, "sinceMs", reading.sinceMs))
        return JsonObject(fields)
    }

    private fun battery(reading: BatteryReading): JsonObject {
        val fields = linkedMapOf<String, JsonElement>()
        putIfKnown(fields, "percent", wholeField(BATTERY, "percent", reading.percent?.toLong()))
        reading.charging?.let { fields["charging"] = JsonPrimitive(it) }
        return JsonObject(fields)
    }

    /** The generation is written only with a mobile network (12.5). */
    private fun signal(reading: SignalReading): JsonObject {
        val fields = linkedMapOf<String, JsonElement>()
        putIfKnown(fields, "network", choiceField(SIGNAL, "network", reading.network))
        if (reading.network == "cell") putIfKnown(fields, "generation", choiceField(SIGNAL, "generation", reading.generation))
        putIfKnown(fields, "bars", wholeField(SIGNAL, "bars", reading.bars?.toLong()))
        return JsonObject(fields)
    }

    private fun putIfKnown(fields: MutableMap<String, JsonElement>, key: String, value: JsonElement?) {
        if (value != null) fields[key] = value
    }

    private fun rule(group: String, field: String): Contract.Field =
        checkNotNull(Contract.sensorFields[group]?.get(field)) { "no rule for $group.$field" }

    private fun inRange(group: String, field: String, value: Double): Boolean {
        val rule = rule(group, field)
        return (rule.min == null || value >= rule.min) && (rule.max == null || value <= rule.max)
    }

    private fun numberField(group: String, field: String, value: Double?): JsonElement? =
        value?.takeIf { it.isFinite() && inRange(group, field, it) }?.let { JsonPrimitive(it) }

    private fun wholeField(group: String, field: String, value: Long?): JsonElement? =
        value?.takeIf { inRange(group, field, it.toDouble()) }?.let { JsonPrimitive(it) }

    private fun choiceField(group: String, field: String, value: String?): JsonElement? =
        value?.takeIf { rule(group, field).values?.contains(it) == true }?.let { JsonPrimitive(it) }

    // ---- parsing ----

    private fun parseLocation(group: JsonObject): LocationReading {
        val lat = group.checkedNumber(LOCATION, "lat")
        val lon = group.checkedNumber(LOCATION, "lon")
        if ((lat == null) != (lon == null)) throw BadField("lat", "lat and lon come together")
        return LocationReading(
            lat = lat,
            lon = lon,
            accuracyM = group.checkedNumber(LOCATION, "accuracyM"),
            altitudeM = group.checkedNumber(LOCATION, "altitudeM"),
            speedMps = group.checkedNumber(LOCATION, "speedMps"),
            courseDeg = group.checkedNumber(LOCATION, "courseDeg"),
            fixMs = group.checkedWhole(LOCATION, "fixMs"),
        )
    }

    private fun parseHeading(group: JsonObject): HeadingReading = HeadingReading(
        magneticDeg = group.checkedNumber(HEADING, "magneticDeg"),
        trueDeg = group.checkedNumber(HEADING, "trueDeg"),
        accuracy = group.checkedChoice(HEADING, "accuracy"),
    )

    private fun parseSteps(group: JsonObject): StepsReading = StepsReading(
        today = group.checkedWhole(STEPS, "today"),
        sinceMs = group.checkedWhole(STEPS, "sinceMs"),
    )

    private fun parseBattery(group: JsonObject): BatteryReading = BatteryReading(
        percent = group.checkedWhole(BATTERY, "percent")?.toInt(),
        charging = group.flagOrNull("charging"),
    )

    /** The generation is checked like any choice, then kept only with a mobile network. */
    private fun parseSignal(group: JsonObject): SignalReading {
        val network = group.checkedChoice(SIGNAL, "network")
        val generation = group.checkedChoice(SIGNAL, "generation")
        return SignalReading(
            network = network,
            generation = generation.takeIf { network == "cell" },
            bars = group.checkedWhole(SIGNAL, "bars")?.toInt(),
        )
    }

    private fun JsonObject.checkedNumber(group: String, field: String): Double? =
        numberOrNull(field)?.also { checkInRange(group, field, it) }

    private fun JsonObject.checkedWhole(group: String, field: String): Long? =
        wholeOrNull(field)?.also { checkInRange(group, field, it.toDouble()) }

    private fun JsonObject.checkedChoice(group: String, field: String): String? =
        textOrNull(field)?.also { if (rule(group, field).values?.contains(it) != true) throw BadField(field, "not a known value") }

    private fun checkInRange(group: String, field: String, value: Double) {
        if (!inRange(group, field, value)) throw BadField(field, "out of range")
    }
}
