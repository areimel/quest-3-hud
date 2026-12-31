// Needs the documents (docs) and the store (store) packages.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.store.MemorySyncHistory
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.wire.WireDoc
import com.areimel.quest3hud.link.docs.DocumentCodec
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

private const val T0 = 1_798_675_200_000L

class PhoneActionsTest {
    private var now = T0
    private val documents = Documents(MemoryDocStore(), "ph_0011223344556677", MemorySyncHistory(everSynced = true)) { now }.apply { seed() }
    private val places = object : PlaceSearch {
        override suspend fun search(query: String) = listOf(Place("Leeds", 53.8, -1.5))
    }
    private val actions = PhoneActions(documents, LinkClock({ now }), places)

    private fun json(text: String) = parseJson(text) as JsonObject
    private fun refusal(block: suspend () -> Any?): String? =
        assertThrows(Refused::class.java) { runBlocking { block() } }.message

    @Test fun offersExactlyThePhoneOps() {
        val expected = (RepoFiles.contract()["phoneOps"] as JsonArray).map { it.jsonPrimitive.content }
        assertEquals(expected.toSet(), actions.ids)
    }

    @Test fun eachOperationTakesAGoodInputAndRefusesABadOne() = runBlocking {
        val good = linkedMapOf(
            "profiles.list" to "{}",
            "profiles.activate" to """{"profileId":"desk"}""",
            "prefs.get" to "{}",
            "prefs.set" to """{"brightness":0.5,"glow":"Low"}""",
            "weather.get" to "{}",
            "weather.searchPlaces" to """{"query":"Leeds"}""",
            "weather.setPlace" to """{"placeName":"Leeds","latitude":53.8,"longitude":-1.5}""",
            "weather.clearPlace" to "{}",
            "weather.setUnit" to """{"unit":"Fahrenheit"}""",
            "notes.lists" to "{}",
            "notes.get" to """{"listId":"to-do"}""",
            "notes.addLine" to """{"listId":"to-do","text":"New","index":0}""",
            "notes.setLine" to """{"listId":"to-do","index":0,"text":"Changed","done":true}""",
            "notes.toggleLine" to """{"listId":"to-do","index":0}""",
            "notes.removeLine" to """{"listId":"to-do","index":0}""",
            "notes.clearDone" to """{"listId":"to-do"}""",
            "notes.createList" to """{"name":"Errands"}""",
            "notes.renameList" to """{"listId":"errands","name":"Chores"}""",
            "notes.deleteList" to """{"listId":"errands"}""",
            "timer.get" to "{}",
            "timer.setMode" to """{"mode":"Countdown"}""",
            "timer.setCountdown" to """{"duration":"5m","start":false}""",
            "timer.start" to "{}",
            "timer.pause" to "{}",
            "timer.reset" to "{}",
            "timer.acknowledge" to "{}",
        )
        assertEquals(actions.ids, good.keys)
        for ((id, input) in good) {
            if (id == "timer.acknowledge") {
                actions.setCountdown(1000, true)
                now += 2000
            }
            actions.invoke(id, json(input))
        }
        for (id in actions.ids) refusal { actions.invoke(id, json("""{"unknownField":1}""")) }
        val bad = mapOf(
            "profiles.activate" to """{"profileId":"nope"}""",
            "prefs.set" to """{"glow":"Max"}""",
            "weather.searchPlaces" to """{"query":"  "}""",
            "weather.setPlace" to """{"placeName":"x","latitude":91,"longitude":0}""",
            "weather.setUnit" to """{"unit":"Kelvin"}""",
            "notes.addLine" to """{"listId":"to-do","text":5}""",
            "notes.toggleLine" to """{"listId":"to-do","index":-1}""",
            "timer.setMode" to """{"mode":"Egg"}""",
            "timer.setCountdown" to """{"duration":0}""",
        )
        for ((id, input) in bad) refusal { actions.invoke(id, json(input)) }
        refusal { actions.invoke("notes.deleteList", json("{}")) }
        Unit
    }

    @Test fun refusesWhatThePcRefuses() = runBlocking {
        assertEquals("The line has no text.", refusal { actions.addLine("to-do", "  ", true) })
        assertEquals("There is no list called \"x\".", refusal { actions.clearDone("x") })
        assertEquals("Only a tick-box line can be ticked.", refusal { actions.toggleLine("to-do", 2) })
        repeat(30 - actions.noteLists().first { it.id == "to-do" }.lines.size) { actions.addLine("to-do", "a", true) }
        assertEquals("The list is full: it holds at most 30 lines.", refusal { actions.addLine("to-do", "a", true) })
        assertEquals("The timer is not running.", refusal { actions.pauseTimer() })
    }

    @Test fun clearsDoneLinesByListName() = runBlocking {
        actions.toggleLine("To-do", 0)
        val after: NoteList = actions.clearDone("to-do")
        assertEquals(listOf("Drink some water", "Top task first"), after.lines.map { it.text })
    }

    @Test fun writesNothingWhenNothingChanges() = runBlocking {
        val before = listOf("prefs", "weather", "timer", "notes/to-do").map { documents.row(it)?.rev }
        actions.setPrefs { it }
        actions.clearPlace()
        actions.clearDone("to-do")
        actions.activateProfile("workbench")
        assertEquals(before, listOf("prefs", "weather", "timer", "notes/to-do").map { documents.row(it)?.rev })
    }

    @Test fun clampsPreferences() = runBlocking {
        val prefs = actions.setPrefs { it.copy(brightness = 9.0, curveRadius = 0.0) }
        assertEquals(1.0, prefs.brightness, 0.0)
        assertEquals(0.6, prefs.curveRadius, 0.0)
    }

    @Test fun aResetBeatsALateAutomaticChange() = runBlocking {
        val headset = "hs_0011223344556677"
        val started = actions.setCountdown(300_000, true)
        now = T0 + 60_000
        val reset = actions.resetTimer()
        val late = TimerEngine.advance(started, T0 + 300_000).timer
        documents.applyRemote(listOf(WireDoc("timer", Revision(T0 + 1, headset), DocumentCodec.write(late), false)))
        assertEquals(reset, actions.timer())
    }
}
