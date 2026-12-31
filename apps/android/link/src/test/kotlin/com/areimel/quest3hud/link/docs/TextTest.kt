package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class TextTest {
    @Test
    fun noteListIdCasesOfTheContract() {
        for (item in RepoFiles.contract().obj("noteListIds").items("cases")) {
            val case = item as JsonObject
            val taken = case.items("taken").map { (it as JsonPrimitive).content }
            assertEquals(case.text("id"), Text.noteListId(case.text("name"), taken))
        }
    }

    @Test
    fun trimsCSharpWhiteSpace() {
        assertEquals("a", Text.trim("\u0085 a \u3000"))
        assertEquals("\uFEFFa\uFEFF", Text.trim("\uFEFFa\uFEFF"))
        assertEquals("\u001Ca", Text.trim("\u001Ca"))
    }

    @Test
    fun joinsAndFlattens() {
        assertEquals("a b c", Text.joined(" a \r\n\r\n b\u2028c\u0085 ", 80))
        assertEquals("a  b\u2028c", Text.flat(" a\r\nb\u2028c ", 80))
    }

    @Test
    fun cutKeepsSurrogatePairsAndTrimsTheEnd() {
        assertEquals("ab", Text.truncate("ab\uD83D\uDE00", 3))
        assertEquals("ab", Text.truncate("ab cd", 3))
        assertEquals("abc", Text.truncate("abc", 3))
        assertEquals("", Text.truncate("abc", 0))
    }

    @Test
    fun casing() {
        assertEquals("ix", Text.noteListId("\u0130x", emptyList()))
        assertTrue(Text.sameIgnoringCase("To-Do", "to-do"))
        assertEquals("\u00DF", Text.foldCase("\u00DF"))
    }

    @Test
    fun ids() {
        assertEquals(Ids.DocId("notes", "to-do"), Ids.parse("notes/to-do"))
        assertEquals(Ids.DocId("timer", null), Ids.parse("timer"))
        assertEquals(Ids.DocId("scan", "a1"), Ids.parse("scan/a1"))
        assertNull(Ids.parse("timer\n"))
        assertNull(Ids.parse("notes/a b"))
        val id = Ids.newDeviceId()
        assertTrue(Ids.isDevice(id, "ph"))
        assertTrue(!Ids.isDevice(id, "pc"))
    }

    @Test
    fun batchOrders() {
        fun doc(id: String, deleted: Boolean = false) = WireDoc(id, Revision(1, "ph_0011223344556677"), null, deleted)
        val docs = listOf(doc("notes/b", true), doc("prefs"), doc("notes/a"), doc("profile/z", true))
        fun order(by: Comparator<WireDoc>) = docs.sortedWith(by).map { it.id }
        assertEquals(listOf("notes/a", "prefs", "profile/z", "notes/b"), order(Ids.sendOrder))
        assertEquals(listOf("profile/z", "notes/a", "notes/b", "prefs"), order(Ids.applyOrder))
    }
}
