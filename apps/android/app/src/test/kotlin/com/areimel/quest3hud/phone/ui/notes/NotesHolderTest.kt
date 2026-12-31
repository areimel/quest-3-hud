package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.phone.ui.HolderFixture
import kotlinx.coroutines.flow.first
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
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
        holder.add("full", "One more", true).join()
        assertTrue(holder.messages.first().text.orEmpty().startsWith("The list is full"))
    }
}
