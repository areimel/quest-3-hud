package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.objOrNull
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class RevisionsTest {
    private val file = RepoFiles.vectors("revisions")

    private fun cases(name: String): List<JsonObject> = file.items(name).map { it as JsonObject }
    private fun rev(json: JsonObject) = Revision(json.whole("t"), json.text("d"))
    private fun entry(json: JsonObject) =
        ManifestEntry(rev(json.obj("rev")), json.getValue("deleted").jsonPrimitive.content == "true")
    private fun revs(json: JsonObject) = json.mapValues { rev(it.value as JsonObject) }
    private fun texts(json: JsonArray) = json.map { it.jsonPrimitive.content }

    @Test
    fun compare() {
        for (case in cases("compare") + cases("phoneCompare")) {
            val name = case.text("name")
            val local = case.objOrNull("local")?.let(::entry)
            val incoming = entry(case.obj("incoming"))
            val winner = case.text("winner")
            val expected = if (winner == "incoming") Decision.APPLY else Decision.IGNORE
            assertEquals(name, expected, classify(local, "notes/bench", incoming))
            if (winner == "same") assertEquals(name, 0, compareRevisions(incoming.rev, local!!.rev))
        }
    }

    @Test
    fun next() {
        for (case in cases("next") + cases("phoneNext")) {
            val made = nextRevision(case.whole("nowMs"), case.text("device"), case.objOrNull("previous")?.let(::rev))
            assertEquals(case.text("name"), rev(case.obj("expected")), made)
        }
    }

    @Test
    fun sequences() {
        for (case in cases("sequences")) {
            val all = listOf("A", "B", "C").associateWith { rev(case.obj(it)) }
            val winner = all.entries.maxWith { a, b -> compareRevisions(a.value, b.value) }.key
            assertEquals(case.text("name"), case.text("expectedWinner"), winner)
        }
    }

    @Test
    fun manifestDiff() {
        for (case in cases("manifestDiff")) {
            val mine = revs(case.obj("mine")).mapValues { ManifestEntry(it.value, false) }
            val plan = diffManifests(mine, revs(case.obj("theirs")))
            assertEquals(case.text("name"), texts(case.items("iSend")), plan.send)
            assertEquals(case.text("name"), texts(case.items("theySend")), plan.expect)
        }
    }

    @Test
    fun tombstoneExpiry() {
        for (case in cases("tombstoneExpiry")) {
            val expired = isTombstoneExpired(case.whole("t"), case.whole("nowMs"))
            assertEquals(case.text("name"), case.text("expected") == "drop", expired)
        }
    }

    @Test
    fun oldestTombstonesBeyondTheLimitAreDropped() {
        val manifest = (0..1001).associate { "scan/$it" to ManifestEntry(Revision(it + 1L, "pc"), true) } +
            ("timer" to ManifestEntry(Revision(0, "pc"), false))
        assertEquals(listOf("scan/0", "scan/1"), tombstonesToDrop(manifest, 2000))
    }

    @Test
    fun skew() {
        for (case in cases("skew")) {
            val local = case.objOrNull("local")?.let(::entry)
            val decision = classify(local, "notes/bench", entry(case.obj("incoming")), case.whole("nowMs"))
            assertEquals(case.text("name"), case.text("expected"), decision.name.lowercase())
        }
    }

    @Test
    fun repair() {
        for (case in cases("repair")) {
            val made = repaired(
                rev(case.obj("mine")), case.objOrNull("theirs")?.let(::rev), case.whole("nowMs"), case.text("device"),
            )
            assertEquals(case.text("name"), case.objOrNull("expected")?.let(::rev), made)
        }
    }

    @Test
    fun servedKinds() {
        for (case in cases("servedKinds")) {
            val kinds = case["docKinds"]?.takeUnless { it is JsonNull }?.let { texts(it as JsonArray) }
            val served = texts(case.items("ids")).filter { isServed(it, kinds) }
            assertEquals(case.textOrNull("name"), texts(case.items("served")), served)
        }
    }
}
