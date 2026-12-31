package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.store.DocRow
import com.areimel.quest3hud.link.store.Revision
import org.junit.Assert.assertEquals
import org.junit.Test

class BodiesTest {
    @Test
    fun toStringShowsNoContent() {
        val list = NoteList("bench", "secret name", listOf(NoteLine("secret line", true, false)))
        assertEquals("NoteList", list.toString())
        assertEquals("NoteLine", list.lines[0].toString())
        assertEquals("Weather", Weather("Home", 1.0, 2.0, true, "Celsius").toString())
        assertEquals("DocRow(timer)", DocRow("timer", Revision(1, "ph_0011223344556677"), "{}").toString())
    }
}
