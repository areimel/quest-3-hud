package com.areimel.quest3hud.phone.store

import com.areimel.quest3hud.link.store.DocRow
import com.areimel.quest3hud.link.store.Revision
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test

/** A table whose transaction is a copy of the rows. */
private class MapTable : RowTable {
    val rows = LinkedHashMap<String, DocRow>()
    private var before: Map<String, DocRow>? = null

    override fun begin() {
        check(before == null) { "transactions must not nest" }
        before = LinkedHashMap(rows)
    }

    override fun end(success: Boolean) {
        if (!success) {
            rows.clear()
            rows.putAll(before!!)
        }
        before = null
    }

    override fun read(id: String) = rows[id]
    override fun readAll() = rows.values.toList()
    override fun write(row: DocRow) {
        rows[row.id] = row
    }

    override fun delete(id: String) {
        rows.remove(id)
    }
}

class TransactionalDocStoreTest {
    private val store = TransactionalDocStore(MapTable())

    private fun row(id: String, t: Long) = DocRow(id, Revision(t, "ph_0000000000000000"), "{}")
    private fun fail(): Nothing = throw IllegalStateException("no")

    @Test
    fun aThrowRollsBack() {
        store.write(row("a", 1))
        assertThrows(IllegalStateException::class.java) {
            store.transaction {
                store.write(row("a", 2))
                store.write(row("b", 2))
                fail()
            }
        }
        assertEquals(listOf(row("a", 1)), store.readAll())
    }

    @Test
    fun aFailedInnerTransactionKeepsTheOuterOne() {
        store.write(row("a", 1))
        store.transaction {
            store.write(row("b", 1))
            assertThrows(IllegalStateException::class.java) {
                store.transaction {
                    store.delete(listOf("a", "b"))
                    store.write(row("c", 1))
                    fail()
                }
            }
        }
        assertEquals(setOf(row("a", 1), row("b", 1)), store.readAll().toSet())
    }

    @Test
    fun theOuterRollbackAlsoTakesBackAnInnerCommit() {
        assertThrows(IllegalStateException::class.java) {
            store.transaction {
                store.transaction { store.write(row("a", 1)) }
                fail()
            }
        }
        assertNull(store.read("a"))
    }

    @Test
    fun anInnerCommitIsUndoneByTheLevelAroundIt() {
        store.transaction {
            assertThrows(IllegalStateException::class.java) {
                store.transaction {
                    store.transaction { store.write(row("a", 1)) }
                    fail()
                }
            }
            store.write(row("b", 1))
        }
        assertEquals(listOf(row("b", 1)), store.readAll())
    }
}
