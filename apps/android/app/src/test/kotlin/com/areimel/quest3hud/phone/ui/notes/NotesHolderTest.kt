package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.LINE_GONE
import com.areimel.quest3hud.link.actions.SeenLine
import com.areimel.quest3hud.link.actions.isFull
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.phone.ui.HolderFixture
import com.areimel.quest3hud.phone.ui.MapSavedValues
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
        assertFalse(list.isFull)
        assertTrue(list.copy(lines = List(Contract.NotesLimits.MAX_LINES_PER_LIST) { note }).isFull)
        assertEquals(Contract.NotesLimits.MAX_LINE_LENGTH, limitLine("x".repeat(200)).length)
        assertEquals(Contract.NotesLimits.MAX_NAME_LENGTH, limitName("x".repeat(200)).length)
    }

    @Test
    fun undoPutsARemovedTickedLineBackInPlace() = fixture.run {
        with(fixture) {
            put(NoteList("shop", "Shop", listOf(bread, milk, note)))
            holder.remove("shop", seen(1)).join()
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

    private fun seen(index: Int) = SeenLine.of(lines(), index)

    private fun lines(id: String = "shop") = (fixture.documents.get("notes/$id") as NoteList).lines

    @Test
    fun aLineTickedMeanwhileIsStillSaved() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        holder.startEdit("shop", seen(0))
        holder.typeEdit("Rye bread")
        put(NoteList("shop", "Shop", listOf(note, bread.copy(done = true))))
        holder.saveEdit()?.join()
        assertNull(holder.editing.value)
        assertEquals(listOf(note, NoteLine("Rye bread", isCheckbox = true, done = true)), lines())
    }

    @Test
    fun aRefusedSaveKeepsTheTypedTextAndSaysWhy() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        holder.startEdit("shop", seen(0))
        holder.typeEdit("Rye bread")
        put(NoteList("shop", "Shop", listOf(note)))
        holder.saveEdit()?.join()
        val edit = holder.editing.value!!
        assertEquals("Rye bread", edit.text)
        assertEquals(LINE_GONE, edit.problem)
        assertFalse(edit.saving)
        assertEquals(listOf(note), lines())
    }

    @Test
    fun removeTakesTheShownLineWhereverItMovedAndUndoRestoresItAsItWas() = fixture.run {
        put(NoteList("shop", "Shop", listOf(note, bread.copy(done = true))))
        holder.remove("shop", SeenLine.of(listOf(bread), 0)).join()
        assertEquals(listOf(note), lines())
        holder.messages.first().action()
        withTimeout(5_000) { while (lines().size < 2) delay(5) }
        assertEquals(listOf(note, bread.copy(done = true)), lines())
    }

    @Test
    fun aTickAlreadyMadeIsNotUndone() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread.copy(done = true))))
        holder.toggle("shop", SeenLine.of(listOf(bread), 0)).join()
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

        holder.startEdit("shop", seen(0))
        holder.saveEdit()?.join()
        assertNull("unchanged text writes nothing", holder.editing.value)
        holder.startEdit("shop", seen(0))
        holder.typeEdit("Rye")
        holder.saveEdit()?.join()
        assertEquals("Could not save.", holder.editing.value?.problem)

        holder.toggle("shop", SeenLine.of(listOf(bread), 0)).join()
        assertEquals("Could not save.", holder.messages.first().text)
    }

    @Test
    fun whatWasOpenAndTypedComesBackAfterProcessDeath() = fixture.run {
        put(NoteList("shop", "Shop", listOf(bread)))
        val saved = MapSavedValues()
        val before = NotesHolder(fixture.documents, fixture.actions, fixture.scope, saved)
        before.open("shop")
        before.typeDraft("Eggs")
        before.startEdit("shop", seen(0))
        before.typeEdit("Rye")

        val after = NotesHolder(fixture.documents, fixture.actions, fixture.scope, saved)
        assertEquals("Eggs", after.draft.value)
        assertEquals("Rye", after.editing.value?.text)
        with(fixture) { after.state.await { it.open?.id == "shop" } }
    }

    @Test
    fun aNewListIsOpenedAndARefusedNameStaysInTheDialog() = fixture.run {
        with(fixture) {
            holder.startNewList()
            holder.typeName("Errands")
            holder.saveName()?.join()
            assertNull(holder.naming.value)
            val made = holder.state.await { it.open != null }.open!!
            assertEquals("Errands", made.name)

            holder.startNewList()
            holder.typeName("errands")
            holder.saveName()?.join()
            assertEquals("There is already a list called \"Errands\".", holder.naming.value?.problem)
            holder.cancelName()

            holder.startRename(made)
            holder.typeName("Chores")
            holder.saveName()?.join()
            holder.state.await { it.open?.name == "Chores" }
            holder.deleteList(made.id).join()
            holder.state.await { model -> model.open == null && model.lists.none { it.id == made.id } }
        }
    }
}
