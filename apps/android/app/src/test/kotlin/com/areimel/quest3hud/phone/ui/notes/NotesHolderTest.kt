package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.phone.ui.HolderFixture
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.withTimeout
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class NotesHolderTest {
    private val fixture = HolderFixture()
    private val holder = NotesHolder(fixture.documents, fixture.actions, fixture.scope)

    private val milk = NoteLine("Milk", isCheckbox = true, done = true)
    private val bread = NoteLine("Bread", isCheckbox = true, done = false)
    private val note = NoteLine("Note", isCheckbox = false, done = false)

    private fun put(list: NoteList) = fixture.documents.commit(listOf(DocChange.Put("notes/${list.id}", list)))

    @Test
    fun limitsAndCounts() {
        val list = NoteList("a", "A", listOf(milk, bread, note))
        assertEquals(1, openCount(list))
        assertTrue(hasDone(list))
        assertFalse(isFull(list))
        assertTrue(isFull(list.copy(lines = List(Contract.NotesLimits.MAX_LINES_PER_LIST) { note })))
        assertEquals(Contract.NotesLimits.MAX_LINE_LENGTH, limitLine("x".repeat(200)).length)
        assertEquals(2, positionOf(list, 0, note))
        assertEquals(-1, positionOf(list, 0, NoteLine("Gone", isCheckbox = true, done = false)))
    }

    @Test
    fun undoPutsARemovedTickedLineBackInPlace() = fixture.run {
        with(fixture) {
            put(NoteList("shop", "Shop", listOf(bread, milk, note)))
            holder.remove("shop", 1, milk).join()
            val message = holder.messages.first()
            holder.open("shop")
            holder.state.await { it.open?.lines == listOf(bread, note) }

            message.action()
            holder.state.await { it.open?.lines == listOf(bread, milk, note) }
        }
    }

    @Test
    fun aDeletedOpenListGoesBackToTheLists() = fixture.run {
        with(fixture) {
            put(NoteList("shop", "Shop", emptyList()))
            holder.open("shop")
            holder.state.await { it.open?.id == "shop" }

            documents.commit(listOf(DocChange.Delete("notes/shop")))
            val model = holder.state.await { it.open == null }
            assertFalse(model.lists.any { it.id == "shop" })
        }
    }

    @Test
    fun aFullListRefusesWithASentence() = fixture.run {
        put(NoteList("full", "Full", List(Contract.NotesLimits.MAX_LINES_PER_LIST) { note }))
        holder.typeDraft("One more")
        holder.add("full", true)
        assertTrue(holder.messages.first().text.orEmpty().startsWith("The list is full"))
        assertEquals("One more", holder.draft.value)
    }

    private fun lines(id: String = "shop") = (fixture.documents.get("notes/$id") as NoteList).lines

    @Test
    fun aLineTickedMeanwhileIsStillSaved() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        holder.startEdit("shop", 0, bread)
        holder.typeEdit("Rye bread")
        put(NoteList("shop", "Shop", listOf(note, bread.copy(done = true))))
        holder.saveEdit()?.join()
        assertNull(holder.editing.value)
        assertEquals(listOf(note, NoteLine("Rye bread", isCheckbox = true, done = true)), lines())
    }

    @Test
    fun aRefusedSaveKeepsTheTypedTextAndSaysWhy() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        holder.startEdit("shop", 0, bread)
        holder.typeEdit("Rye bread")
        put(NoteList("shop", "Shop", listOf(note)))
        holder.saveEdit()?.join()
        val edit = holder.editing.value!!
        assertEquals("Rye bread", edit.text)
        assertEquals("The list changed. Try again.", edit.problem)
        assertFalse(edit.saving)
        assertEquals(listOf(note), lines())
    }

    @Test
    fun removeTakesTheShownLineWhereverItMovedAndUndoRestoresItAsItWas() = fixture.run {
        put(NoteList("shop", "Shop", listOf(note, bread.copy(done = true))))
        holder.remove("shop", 0, bread).join()
        assertEquals(listOf(note), lines())
        holder.messages.first().action()
        withTimeout(5_000) { while (lines().size < 2) delay(5) }
        assertEquals(listOf(note, bread.copy(done = true)), lines())
    }

    @Test
    fun aTickAlreadyMadeIsNotUndone() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread.copy(done = true))))
        holder.toggle("shop", 0, bread).join()
        assertEquals(listOf(bread.copy(done = true)), lines())
    }

    @Test
    fun aFailedWriteSaysSoAndKeepsWhatWasTyped() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        fixture.full = true
        holder.typeDraft("Eggs")
        holder.add("shop", true)
        assertEquals("Could not save.", holder.messages.first().text)
        assertEquals("Eggs", holder.draft.value)

        holder.startEdit("shop", 0, bread)
        holder.saveEdit()?.join()
        assertNull("unchanged text writes nothing", holder.editing.value)
        holder.startEdit("shop", 0, bread)
        holder.typeEdit("Rye")
        holder.saveEdit()?.join()
        assertEquals("Could not save.", holder.editing.value?.problem)

        holder.toggle("shop", 0, bread).join()
        assertEquals("Could not save.", holder.messages.first().text)
    }
}
