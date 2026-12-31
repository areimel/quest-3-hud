package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** SensorCodec.write's rules for what a phone leaves out, and parse's refusals. */
class SensorCodecTest {
    private val at = 1798675200000L
    private val fresh = at - 1000

    private fun data(snapshot: SensorSnapshot, atMs: Long = at) = SensorsData(atMs, snapshot)

    private fun location(
        lat: Double? = 53.79648, lon: Double? = -1.54785, accuracy: Double? = null, altitude: Double? = null,
        speed: Double? = null, course: Double? = null, fix: Long? = fresh,
    ) = LocationReading(lat, lon, accuracy, altitude, speed, course, fix)

    private fun writeLocation(reading: LocationReading): Map<String, Any?> {
        val json = SensorCodec.write(data(SensorSnapshot(location = reading)))
        return (json["location"] as kotlinx.serialization.json.JsonObject).mapValues { it.value.toString() }
    }

    @Test
    fun writesTheHeaderFields() {
        val json = SensorCodec.write(data(SensorSnapshot()))
        assertEquals("sensors.data", json["type"].toString().trim('"'))
        assertEquals("1", json["v"].toString())
        assertEquals(at.toString(), json["atMs"].toString())
        assertEquals(setOf("type", "v", "atMs"), json.keys)
    }

    @Test
    fun aNaNPositionLeavesOutBothCoordinates() {
        val fields = writeLocation(location(lat = Double.NaN, accuracy = 4.5))
        assertFalse(fields.containsKey("lat"))
        assertFalse(fields.containsKey("lon"))
        assertEquals("4.5", fields["accuracyM"])
    }

    @Test
    fun oneCoordinateWithoutTheOtherLeavesOutBoth() {
        for (reading in listOf(location(lon = Double.POSITIVE_INFINITY), location(lon = null), location(lat = null))) {
            val fields = writeLocation(reading)
            assertFalse(fields.containsKey("lat"))
            assertFalse(fields.containsKey("lon"))
        }
    }

    @Test
    fun outOfRangeValuesAreLeftOutNotCut() {
        val fields = writeLocation(location(accuracy = 100001.0, altitude = 20000.0))
        assertFalse(fields.containsKey("accuracyM"))
        assertEquals("20000.0", fields["altitudeM"])
    }

    @Test
    fun speedAndCourseAreLeftOutOnceTheFixIsOverTenSeconds() {
        val old = writeLocation(location(speed = 1.4, course = 271.5, fix = at - 10001))
        assertFalse(old.containsKey("speedMps"))
        assertFalse(old.containsKey("courseDeg"))
        val exactlyTen = writeLocation(location(speed = 1.4, course = 271.5, fix = at - 10000))
        assertTrue(exactlyTen.containsKey("speedMps"))
        assertTrue(exactlyTen.containsKey("courseDeg"))
    }

    @Test
    fun aFixWithoutATimeKeepsItsSpeed() {
        val fields = writeLocation(location(speed = 1.4, fix = null))
        assertEquals("1.4", fields["speedMps"])
    }

    @Test
    fun generationIsWrittenOnlyWithCell() {
        val wifi = SensorCodec.write(data(SensorSnapshot(signal = SignalReading("wifi", "5g", 2))))
        assertFalse((wifi["signal"] as kotlinx.serialization.json.JsonObject).containsKey("generation"))
        val cell = SensorCodec.write(data(SensorSnapshot(signal = SignalReading("cell", "5g", 3))))
        assertEquals("\"5g\"", (cell["signal"] as kotlinx.serialization.json.JsonObject)["generation"].toString())
    }

    @Test
    fun aValueOutsideTheListsIsLeftOut() {
        val json = SensorCodec.write(
            data(SensorSnapshot(heading = HeadingReading(361.0, 10.0, "High"), battery = BatteryReading(101, true))),
        )
        val heading = json["heading"] as kotlinx.serialization.json.JsonObject
        assertEquals(setOf("trueDeg"), heading.keys)
        val battery = json["battery"] as kotlinx.serialization.json.JsonObject
        assertEquals(setOf("charging"), battery.keys)
    }

    @Test
    fun aPresentGroupWithNothingLeftIsEmptyObject() {
        val unknown = SensorSnapshot().withUnknown(SensorGroup.entries.toSet())
        val json = SensorCodec.write(data(unknown))
        for (group in SensorGroup.entries) assertEquals("{}", json[group.wire].toString())
        assertEquals("{}", SensorCodec.write(data(SensorSnapshot(steps = StepsReading(-1, null))))["steps"].toString())
    }

    @Test
    fun aNegativeTimeIsRefused() {
        val refused = runCatching { SensorCodec.write(data(SensorSnapshot(), atMs = -1)) }
        assertTrue(refused.isFailure)
        assertTrue(refused.exceptionOrNull() is IllegalArgumentException)
    }

    @Test
    fun parseReadsAnEmptyLocationAsAPresentGroupWithUnknownValues() {
        val parsed = checkNotNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"location":{}}"""))
        assertNotNull(parsed.snapshot.location)
        assertEquals("{}", SensorCodec.write(parsed)["location"].toString())
    }

    @Test
    fun parseReadsAbsentFieldsAsNull() {
        val parsed = checkNotNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"location":{},"steps":{},"battery":{},"signal":{}}"""))
        with(parsed.snapshot) {
            assertNull(location!!.lat)
            assertNull(location.lon)
            assertNull(steps!!.today)
            assertNull(battery!!.percent)
            assertNull(signal!!.network)
        }
    }

    @Test
    fun parseRefusesTheWrongVersionOrTime() {
        assertNull(parse("""{"type":"sensors.data","v":2,"atMs":5}"""))
        assertNull(parse("""{"type":"sensors.data","v":"1","atMs":5}"""))
        assertNull(parse("""{"type":"sensors.data","v":1}"""))
        assertNull(parse("""{"type":"sensors.data","v":1,"atMs":-5}"""))
        assertNull(parse("""{"type":"sensors.align","v":1,"atMs":5}"""))
    }

    @Test
    fun parseDropsTheWholeMessageForOneBadField() {
        assertNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"location":{"lat":1,"lon":2},"battery":{"percent":101}}"""))
    }

    @Test
    fun parseRefusesOneOfACoordinatePair() {
        assertNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"location":{"lat":10}}"""))
    }

    @Test
    fun parseIgnoresUnknownGroupsAndFields() {
        val parsed = checkNotNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"environment":[1],"battery":{"percent":50,"volts":3.9}}"""))
        assertNull(parsed.snapshot.location)
        assertEquals(50, parsed.snapshot.battery?.percent)
    }

    @Test
    fun parseGivesNoGroupForAGroupThatIsNotAnObject() {
        assertNull(parse("""{"type":"sensors.data","v":1,"atMs":5,"location":[1,2]}"""))
    }

    private fun parse(text: String) = SensorCodec.parse(parseJson(text) as JsonObject)
}
