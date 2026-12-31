package com.areimel.quest3hud.link.docs

import org.junit.Assert.assertEquals
import org.junit.Test

class ProfileCodecTest {
    private val id = "profile/desk"
    private val groups = "groups.0"
    private val options = "groups.0.widgets.0.options"

    private fun limit(path: String, atLimit: Any, past: Any) {
        assertOk(id, profile.with(path, atLimit))
        assertRejected("limit", id, profile.with(path, past))
    }

    private fun group(n: Int) = profile.with("groups.0.id", "g$n").let { (it["groups"] as List<*>)[0]!! }

    @Test
    fun exampleSurvivesWriteThenParse() {
        val body = parsed(id, profile) as Profile
        assertEquals(body, parsed(id, DocumentCodec.write(body)))
        assertEquals(false, "unplaced" in DocumentCodec.write(body))
    }

    @Test
    fun namesAndIds() {
        limit("name", "a".repeat(64), "a".repeat(65))
        limit("themeId", "a".repeat(64), "a".repeat(65))
        limit("$groups.id", "a".repeat(64), "a".repeat(65))
        assertRejected("invalid", id, profile.with("name", ""))
        assertRejected("invalid", id, profile.with("version", 1))
        assertRejected("id-mismatch", "profile/Desk", profile)
        assertRejected("invalid", id, profile.with("$groups.id", "g-right"))
    }

    @Test
    fun followRanges() {
        for ((key, min, max) in listOf(
            Triple("swayStrength", 0.0, 1.5), Triple("deadZoneDegrees", 0.0, 60.0),
            Triple("pitchDeadZoneDegrees", 0.0, 45.0), Triple("easeSeconds", 0.05, 3.0),
            Triple("distance", 0.6, 2.5), Triple("scale", 0.6, 1.6),
        )) {
            assertOk(id, profile.with("follow.$key", min))
            assertOk(id, profile.with("follow.$key", max))
            assertRejected("invalid", id, profile.with("follow.$key", min - 0.01))
            assertRejected("invalid", id, profile.with("follow.$key", max + 0.01))
        }
        assertRejected("invalid", id, profile.with("follow.mode", "Orbit"))
        assertRejected("invalid", id, profile.with("follow.scale", "1"))
    }

    @Test
    fun groupsAndWidgets() {
        limit("groups", List(32, ::group), List(33, ::group))
        val widget = obj("""{"widget":"clock","options":{}}""")
        limit("$groups.widgets", List(8) { widget }, List(9) { widget })
        limit("$groups.widgets.0.widget", "w".repeat(32), "w".repeat(33))
        assertRejected("invalid", id, profile.with("$groups.widgets", emptyList<Any>()))
        assertRejected("invalid", id, profile.with("$groups.section", "Centre"))
        assertOk(id, profile.with("unplaced", listOf(group(1))).with("unplaced.0.section", "s".repeat(64)))
        assertRejected("limit", id, profile.with("unplaced", listOf(group(1))).with("unplaced.0.section", "s".repeat(65)))
    }

    @Test
    fun optionLimits() {
        fun map(n: Int) = obj((1..n).joinToString(",", "{", "}") { "\"k$it\":\"v\"" })
        limit(options, map(16), map(17))
        limit(options, obj("""{"${"k".repeat(32)}":""}"""), obj("""{"${"k".repeat(33)}":""}"""))
        limit("$options.mode", "v".repeat(80), "v".repeat(81))
        assertRejected("invalid", id, profile.with(options, obj("""{"":"v"}""")))
        assertRejected("invalid", id, profile.with("$options.mode", 3))
        assertRejected("invalid", id, profile.with(options, REMOVE))
    }

    @Test
    fun messagesStopAtOptionsAndQuoteNothing() {
        val result = DocumentCodec.parse(id, profile.with("$options.secretkey", "s".repeat(81)))
        assertEquals("groups.0.widgets.0.options: longer than 80", (result as ParsedDoc.Rejected).message)
    }

    @Test
    fun invalidIsReportedBeforeLimit() {
        assertRejected("invalid", id, profile.with("name", "a".repeat(65)).with("follow.mode", "x"))
    }

    @Test
    fun cleaningKeepsUnknownWidgetsAndDropsPage() {
        val body = parsed(
            id,
            profile.with("extra", 1).with("$groups.widgets.0.widget", "novel")
                .with("groups.1.widgets.0.options.page", "2").with("follow.scale", 1.23456),
        ) as Profile
        assertEquals("novel", body.groups[0].widgets[0].widget)
        assertEquals(mapOf("list" to "To-do"), body.groups[1].widgets[0].options)
        assertEquals(1.235, body.follow.scale, 0.0)
        assertEquals(body, DocumentCodec.clean(body))
    }

    @Test
    fun cleanAssignsGroupIdsAndCutsNames() {
        val body = parsed(id, profile) as Profile
        val twice = body.copy(
            name = "a".repeat(63) + "\uD83D\uDE00",
            groups = listOf(body.groups[0], body.groups[0].copy(), body.groups[1].copy(id = "")),
        )
        val clean = DocumentCodec.clean(twice) as Profile
        assertEquals(listOf("g-topright", "g-topright-2", "g-right"), clean.groups.map { it.id })
        assertEquals("a".repeat(63), clean.name)
        assertEquals(clean, DocumentCodec.clean(clean))
    }
}
