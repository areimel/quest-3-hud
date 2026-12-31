package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertNotNull
import org.junit.Test

/** Every case of `packages/schema/vectors/sensors.json`: sub and align through LinkCodec, data through SensorCodec. */
class SensorVectorsTest {
    private val vectors = RepoFiles.vectors("sensors")

    private fun cases(kind: String, valid: Boolean): List<JsonObject> =
        vectors.getValue(kind).jsonObject.getValue(if (valid) "valid" else "invalid").jsonArray
            .map { it.jsonObject.getValue("message").jsonObject }

    private fun readCase(json: JsonObject): Incoming = LinkCodec.read(json.toString(), 1048576)

    @Test
    fun validSubCasesReadLikeTheirExpectedForm() {
        val valid = vectors.getValue("sub").jsonObject.getValue("valid").jsonArray
        for (case in valid) {
            val name = case.jsonObject.getValue("name").toString()
            val message = case.jsonObject.getValue("message").jsonObject
            val expected = case.jsonObject.getValue("expected").jsonObject
            assertEquals(name, readCase(expected), readCase(message))
            assertNotNull(name, (readCase(message) as? Incoming.Message))
        }
    }

    @Test
    fun invalidSubCasesAreIgnoredNotBad() {
        for (message in cases("sub", valid = false)) {
            assertEquals(message.toString(), Incoming.Ignored, readCase(message))
        }
    }

    @Test
    fun alignCasesAreNeverReadByThePhone() {
        for (message in cases("align", valid = true) + cases("align", valid = false)) {
            assertEquals(message.toString(), Incoming.Ignored, readCase(message))
        }
    }

    @Test
    fun validDataCasesWriteBackToTheirExpectedForm() {
        val valid = vectors.getValue("data").jsonObject.getValue("valid").jsonArray
        for (case in valid) {
            val obj = case.jsonObject
            val name = obj.getValue("name").toString()
            val message = obj.getValue("message").jsonObject
            val parsed = checkNotNull(SensorCodec.parse(message)) { name }
            val written = SensorCodec.write(parsed)
            assertEquals(name, canonical(expectedAfterAge(obj.getValue("expected").jsonObject, message)), canonical(written))
        }
    }

    @Test
    fun invalidDataCasesAreDropped() {
        for (message in cases("data", valid = false)) {
            assertNull(message.toString(), SensorCodec.parse(message))
        }
    }

    @Test
    fun speedAndCourseAfterTheMotionAgeAreLeftOutOfWrites() {
        val parsed = checkNotNull(SensorCodec.parse(expectedAfterInput()))
        val text = SensorCodec.write(parsed).toString()
        assertNull(Regex("speedMps|courseDeg").find(text))
    }

    /** Speed and course left out when the fix is older than the motion age: writing does that, so the expected loses them too. */
    private fun expectedAfterAge(expected: JsonObject, message: JsonObject): JsonObject {
        val location = expected["location"] as? JsonObject ?: return expected
        val fix = (location["fixMs"] as? JsonPrimitive)?.content?.toLong() ?: return expected
        val at = (message["atMs"] as JsonPrimitive).content.toLong()
        if (at - fix <= 10000L) return expected
        val trimmed = JsonObject(location.filterKeys { it != "speedMps" && it != "courseDeg" })
        return JsonObject(expected + ("location" to trimmed))
    }

    private fun expectedAfterInput(): JsonObject = checkNotNull(
        parseJson("""{"type":"sensors.data","v":1,"atMs":1798675200000,"location":{"lat":1,"lon":2,"speedMps":3,"courseDeg":4,"fixMs":1798675100000}}""") as JsonObject,
    )

    /** Numbers as doubles and objects in key order, so `1` and `1.0` compare equal. */
    private fun canonical(element: JsonElement): Any? = when (element) {
        is JsonNull -> null
        is JsonObject -> element.toSortedMap().mapValues { canonical(it.value) }
        is JsonArray -> element.map { canonical(it) }
        is JsonPrimitive -> when {
            element.isString -> element.content
            element.content == "true" || element.content == "false" -> element.content.toBoolean()
            else -> element.content.toDouble()
        }
    }
}
