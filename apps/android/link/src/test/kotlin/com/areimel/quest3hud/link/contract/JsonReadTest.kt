package com.areimel.quest3hud.link.contract

import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test

class JsonReadTest {
    private fun read(text: String) = parseJson(text) as JsonObject

    /** Built without `parseJson`, which already refuses unquoted words. */
    private fun raw(text: String) = kotlinx.serialization.json.Json.parseToJsonElement(text) as JsonObject

    @Test
    fun readsEachType() {
        val o = read("""{"s":"a","n":1.5,"w":1.0,"b":false,"o":{},"a":[1]}""")
        assertEquals("a", o.text("s"))
        assertEquals(1.5, o.number("n"), 0.0)
        assertEquals(1L, o.whole("w"))
        assertEquals(false, o.flag("b"))
        assertEquals(0, o.obj("o").size)
        assertEquals(1, o.items("a").size)
    }

    @Test
    fun absentAndNullAreTheSame() {
        val o = read("""{"x":null}""")
        for (key in listOf("x", "y")) {
            assertNull(o.textOrNull(key))
            assertNull(o.wholeOrNull(key))
            assertNull(o.numberOrNull(key))
            assertNull(o.flagOrNull(key))
            assertNull(o.objOrNull(key))
            assertEquals("missing", assertThrows(BadField::class.java) { o.text(key) }.why)
        }
    }

    @Test
    fun wrongTypesAreRefusedWithoutQuotingThem() {
        val o = read("""{"s":"hidden","n":1}""")
        val reads = listOf<() -> Unit>(
            { o.number("s") }, { o.flag("s") }, { o.text("n") }, { o.obj("s") }, { o.items("n") },
        )
        for (read in reads) {
            val error = assertThrows(BadField::class.java) { read() }
            assertEquals(false, "hidden" in error.message.orEmpty())
        }
    }

    @Test
    fun wholeNumbersStayInTheSafeRange() {
        assertEquals(9007199254740991L, read("""{"n":9007199254740991}""").whole("n"))
        for (bad in listOf("9007199254740992", "-9007199254740993", "1.5", "1e999")) {
            assertThrows(bad, BadField::class.java) { raw("""{"n":$bad}""").whole("n") }
        }
    }

    @Test
    fun unquotedWordsAreNeitherNumbersNorBooleans() {
        for (bad in listOf("foo", "NaN", "Infinity", "True", "01", "+1", ".5", "1.")) {
            val o = raw("""{"a":$bad}""")
            assertThrows(bad, BadField::class.java) { o.number("a") }
            assertThrows(bad, BadField::class.java) { o.flag("a") }
            assertNull(bad, parseJson("""{"x":[{"a":$bad}]}"""))
        }
    }

    @Test
    fun unreadableTextIsNull() {
        for (bad in listOf("", "{", "{\"a\":}", "[1] x")) assertNull(bad, parseJson(bad))
        // Must not crash, whether the parser manages the depth or not.
        parseJson("[".repeat(100000) + "]".repeat(100000))
        assertNotNull(parseJson("""{"a":[true,null,-1.5e3,"x"]}"""))
    }
}
