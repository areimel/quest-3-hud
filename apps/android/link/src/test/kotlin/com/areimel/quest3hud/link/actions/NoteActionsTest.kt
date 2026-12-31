// The screen's line actions and the list operations, after packages/core/src/ops/notes.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Profile
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.store.MemorySyncHistory
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

class NoteActionsTest {
    private val documents =
        Documents(MemoryDocStore(), "ph_0011223344556677", MemorySyncHistory(everSynced = true)) { 1_798_675_200_000L }
            .apply { seed() }
    private val places = object : PlaceSearch {
        override suspend fun search(query: String) = emptyList<Place>()
    }
    private val actions = PhoneActions(documents, LinkClock({ 0L }), places)

    private val a = NoteLine("A", isCheckbox = true, done = false)
    private val aDone = a.copy(done = true)
    private val b = NoteLine("B", isCheckbox = true, done = false)

    private fun put(vararg lines: NoteLine) {
        documents.commit(listOf(DocChange.Put("notes/shop", NoteList("shop", "Shop", lines.toList()))))
    }

    private fun lines() = (documents.get("notes/shop") as NoteList).lines
    private fun refusal(block: suspend () -> Any?): String? =
        assertThrows(Refused::class.java) { runBlocking { block() } }.message

    /** Picks line `index` of `seen`, then applies the change to the list as it is now. */
    private fun find(seen: List<NoteLine>, index: Int, vararg now: NoteLine): Any = runBlocking {
        put(*now)
        try {
            actions.changeSeenLine("shop", SeenLine.of(seen, index), LineChange.Remove).index
        } catch (e: Refused) {
            e.message!!
        }
    }

    @Test fun aSeenLineIsFoundByWhatItReads() {
        assertEquals("in place", 0, find(listOf(a, b), 0, a, b))
        assertEquals("moved", 1, find(listOf(a, b), 0, b, a))
        assertEquals("ticked in place", 0, find(listOf(a, b), 0, aDone, b))
        assertEquals("ticked and moved", 1, find(listOf(a, b), 0, b, aDone))
        assertEquals("the one still unticked", 1, find(listOf(a, b), 0, b, a, aDone))
        assertEquals("twin in place", 2, find(listOf(a, b, a), 2, a, b, a))
        assertEquals(LINE_GONE, find(listOf(a, b), 0, b))
        assertEquals("twin gone", LINE_AMBIGUOUS, find(listOf(a, b, a), 2, a, b))
        assertEquals("twins moved", LINE_AMBIGUOUS, find(listOf(a, b, a), 0, b, a, a))
        assertEquals("twin appeared", LINE_AMBIGUOUS, find(listOf(a, b), 0, b, a, a))
        assertEquals("ticked here or moved", LINE_AMBIGUOUS, find(listOf(a, b), 0, aDone, a))
    }

    @Test fun changesApplyToTheSeenLine() = runBlocking {
        put(b, aDone)
        val seen = SeenLine.of(listOf(a, b), 0)
        actions.changeSeenLine("shop", seen, LineChange.Tick(true))
        assertEquals(listOf(b, aDone), lines())
        val changed = actions.changeSeenLine("shop", seen, LineChange.Rewrite("  C "))
        assertEquals(listOf(b, NoteLine("C", isCheckbox = true, done = true)), lines())
        assertEquals(aDone, changed.line)
        put(a)
        assertEquals("A line cannot be blank. Remove it instead.", refusal { actions.changeSeenLine("shop", seen, LineChange.Rewrite(" ")) })
        val note = NoteLine("Note", isCheckbox = false, done = false)
        put(note)
        assertEquals("Only a tick-box line can be ticked.", refusal { actions.changeSeenLine("shop", SeenLine.of(listOf(note), 0), LineChange.Tick(true)) })
    }

    @Test fun aLineIsPutBackAsItWasUnlessTheListIsFull() = runBlocking {
        put(b)
        actions.putBackLine("shop", 5, aDone)
        assertEquals(listOf(b, aDone), lines())
        put(*Array(Contract.NotesLimits.MAX_LINES_PER_LIST) { b })
        assertEquals("The list is full: it holds at most 30 lines.", refusal { actions.putBackLine("shop", 0, a) })
    }

    @Test fun theScreenNeverTakesAnIdForAName() {
        documents.commit(listOf(DocChange.Put("notes/other", NoteList("other", "gone", emptyList()))))
        val missing = "There is no list called \"gone\"."
        assertEquals(missing, refusal { actions.addLineById("gone", "x", true) })
        assertEquals(missing, refusal { actions.clearDoneById("gone") })
        assertEquals(missing, refusal { actions.putBackLine("gone", 0, a) })
        assertEquals(missing, refusal { actions.changeSeenLine("gone", SeenLine.of(listOf(a), 0), LineChange.Remove) })
    }

    @Test fun listsAreCreatedRenamedAndDeletedByThePcRules() = runBlocking {
        val made = actions.createList("  Weekend  jobs ")
        assertEquals(NoteList("weekend-jobs", "Weekend  jobs", emptyList()), made)
        assertEquals("A list needs a name.", refusal { actions.createList("   ") })
        assertEquals("There is already a list called \"Weekend  jobs\".", refusal { actions.createList("WEEKEND  JOBS") })
        assertEquals("WEEKEND  jobs", actions.renameList(made.id, "WEEKEND  jobs").name)
        assertEquals("There is already a list called \"To-do\".", refusal { actions.renameList(made.id, "to-do") })
        actions.deleteList(made.id)
        assertEquals(null, documents.get("notes/${made.id}"))
        for (list in actions.noteLists().drop(1)) actions.deleteList(list.id)
        assertEquals("The last note list cannot be deleted.", refusal { actions.deleteList(actions.noteLists()[0].id) })
    }

    @Test fun aRenameRetargetsTheProfilesThatShowTheList() = runBlocking {
        fun shown(): List<String> = documents.readLibrary().entries.flatMap { entry ->
            (entry.profile.groups + entry.profile.unplaced).flatMap { it.widgets }
                .filter { it.widget == "notes" }.mapNotNull { it.options["list"] }
        }
        val before = shown()
        val name = before.first()
        actions.renameList(name, "Renamed")
        assertEquals(before.map { if (it.equals(name, ignoreCase = true)) "Renamed" else it }, shown())
        val stored = documents.list("profile").filterIsInstance<Profile>()
        assertEquals("only profiles that showed it are written", true, stored.isNotEmpty())
    }
}
