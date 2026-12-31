package com.areimel.quest3hud.link.store

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test

/** What `Documents` needs of rows. Every `DocStore` runs these. */
abstract class DocStoreContract {
    protected abstract fun newStore(): DocStore

    private fun row(id: String, t: Long = 1, body: String? = "{}") = DocRow(id, Revision(t, "pc"), body)

    @Test
    fun writesReadsReplacesAndDeletes() {
        val store = newStore()
        store.transaction {
            assertNull(store.read("timer"))
            store.write(row("timer"))
            store.write(row("notes/a", body = null))
            store.write(row("timer", t = 2, body = "{\"a\":1}"))
            assertEquals(row("timer", 2, "{\"a\":1}"), store.read("timer"))
            assertEquals(row("notes/a", body = null), store.read("notes/a"))
            assertEquals(setOf("timer", "notes/a"), store.readAll().map { it.id }.toSet())
            store.delete(listOf("notes/a", "notes/none"))
            assertEquals(listOf("timer"), store.readAll().map { it.id })
        }
    }

    @Test
    fun idsDifferingInCaseAreSeparateRows() {
        val store = newStore()
        store.transaction {
            store.write(row("notes/a"))
            store.write(row("notes/A"))
            assertEquals(2, store.readAll().size)
        }
    }

    @Test
    fun aThrowingTransactionLeavesTheRowsAsTheyWere() {
        val store = newStore()
        store.transaction { store.write(row("timer")) }
        assertThrows(IllegalStateException::class.java) {
            store.transaction {
                store.write(row("timer", t = 9))
                store.write(row("prefs"))
                store.delete(listOf("timer"))
                error("boom")
            }
        }
        store.transaction { assertEquals(listOf(row("timer")), store.readAll()) }
    }
}
