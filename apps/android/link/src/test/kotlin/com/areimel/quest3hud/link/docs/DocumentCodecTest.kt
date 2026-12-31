package com.areimel.quest3hud.link.docs

import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class DocumentCodecTest {
    private fun roundTrip(id: String, body: kotlinx.serialization.json.JsonObject) {
        val value = parsed(id, body)
        assertEquals(value, parsed(id, DocumentCodec.write(value)))
        assertEquals(value, DocumentCodec.clean(value))
    }

    @Test
    fun examplesSurviveWriteThenParse() {
        roundTrip("notes/to-do", notes)
        roundTrip("timer", timer)
        roundTrip("weather", weather)
        roundTrip("prefs", prefs)
    }

    @Test
    fun kindAndShapeChecks() {
        assertRejected("unknown-kind", "scan/a1", null)
        assertRejected("unknown-kind", "other", notes)
        assertRejected("invalid", "timer", null)
        assertRejected("invalid", "timer", JsonNull)
        assertRejected("invalid", "timer", JsonPrimitive("x"))
        assertRejected("too-large", "timer", timer.with("extra", "a".repeat(65536)))
        assertRejected("id-mismatch", "notes/other", notes)
    }

    @Test
    fun noteRules() {
        val id = "notes/to-do"
        val line = obj("""{"text":"a","isCheckbox":true,"done":true}""")
        assertOk(id, notes.with("name", "n".repeat(24)))
        assertRejected("limit", id, notes.with("name", "n".repeat(25)))
        assertOk(id, notes.with("lines", List(30) { line }))
        assertRejected("limit", id, notes.with("lines", List(31) { line }))
        assertOk(id, notes.with("lines.0.text", "t".repeat(80)))
        assertRejected("limit", id, notes.with("lines.0.text", "t".repeat(81)))
        assertRejected("invalid", id, notes.with("lines.0.text", "a\u0085"))
        assertRejected("invalid", id, notes.with("name", "a\u2028b"))
        assertRejected("invalid", id, notes.with("lines.0.done", "true"))
    }

    @Test
    fun noteRepairs() {
        val body = parsed(
            "notes/to-do",
            notes.with("name", "  ").with("lines.0.text", " \uFEFF ").with("lines.1.text", "  ")
                .with("lines.1.done", true),
        ) as NoteList
        assertEquals("To-do", body.name)
        assertEquals(listOf("\uFEFF"), body.lines.map { it.text })
        val plain = parsed("notes/to-do", notes.with("lines.1.done", true)) as NoteList
        assertEquals(false, plain.lines[1].done)
    }

    @Test
    fun timerRules() {
        for (key in listOf("durationMs", "workMs", "breakMs")) {
            assertOk("timer", timer.with(key, 1000))
            assertOk("timer", timer.with(key, 86400000))
            assertRejected("invalid", "timer", timer.with(key, 999))
            assertRejected("invalid", "timer", timer.with(key, 86400001))
        }
        for (key in listOf("anchorUtcMs", "accumulatedMs", "alertDueUtcMs", "completedPomodoros")) {
            assertOk("timer", timer.with(key, 0))
            assertRejected("invalid", "timer", timer.with(key, -1))
        }
        assertOk("timer", timer.with("completedPomodoros", 2147483647L))
        assertRejected("invalid", "timer", timer.with("completedPomodoros", 2147483648L))
        assertOk("timer", timer.with("label", "l".repeat(40)))
        assertRejected("limit", "timer", timer.with("label", "l".repeat(41)))
        assertRejected("invalid", "timer", timer.with("label", "a\nb"))
        assertRejected("invalid", "timer", timer.with("phase", "Rest"))
        assertRejected("invalid", "timer", timer.with("running", REMOVE))
        assertRejected("invalid", "timer", timer.with("durationMs", 1000.5))
    }

    @Test
    fun weatherRules() {
        assertOk("weather", weather.with("placeName", "p".repeat(120)))
        assertRejected("limit", "weather", weather.with("placeName", "p".repeat(121)))
        for ((key, limit) in listOf("latitude" to 90.0, "longitude" to 180.0)) {
            assertOk("weather", weather.with(key, limit))
            assertOk("weather", weather.with(key, -limit))
            assertRejected("invalid", "weather", weather.with(key, limit + 0.001))
            assertRejected("invalid", "weather", weather.with(key, -limit - 0.001))
        }
        assertRejected("invalid", "weather", weather.with("unit", "Kelvin"))
        val none = parsed("weather", weather.with("hasLocation", false))
        assertEquals(Weather("", 0.0, 0.0, false, "Celsius"), none)
    }

    @Test
    fun prefsRules() {
        for ((path, range) in listOf("brightness" to (0.3 to 1.0), "visor.curveRadius" to (0.6 to 1.0))) {
            assertOk("prefs", prefs.with(path, range.first))
            assertOk("prefs", prefs.with(path, range.second))
            assertRejected("invalid", "prefs", prefs.with(path, range.first - 0.01))
            assertRejected("invalid", "prefs", prefs.with(path, range.second + 0.01))
        }
        assertOk("prefs", prefs.with("activeProfileId", "a".repeat(64)))
        assertRejected("invalid", "prefs", prefs.with("activeProfileId", "a".repeat(65)))
        assertRejected("invalid", "prefs", prefs.with("glow", "High"))
        val older = parsed("prefs", prefs.with("glow", REMOVE).with("motes", null)) as Prefs
        assertEquals("Full" to "Low", older.glow to older.motes)
    }
}
