package com.areimel.quest3hud.phone.store

import com.areimel.quest3hud.link.store.DocRow
import com.areimel.quest3hud.link.store.DocStore
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

/** A table of rows with one real transaction at a time, which never nests. */
interface RowTable {
    fun begin()
    fun end(success: Boolean)
    fun read(id: String): DocRow?
    fun readAll(): List<DocRow>
    fun write(row: DocRow)
    fun delete(id: String)
}

/**
 * A [DocStore] over a [RowTable]. Nested transactions keep their own undo list, so that one that
 * throws takes back only its own writes: Android would roll the outer transaction back with it.
 */
class TransactionalDocStore(private val table: RowTable) : DocStore {
    private val lock = ReentrantLock()

    /** One entry per open level: the rows as they were before that level wrote them. */
    private val undo = ArrayList<LinkedHashMap<String, DocRow?>>()

    /** A nested rollback failed, so nothing of the outer transaction may be kept. */
    private var broken = false

    override fun <T> transaction(block: () -> T): T = lock.withLock {
        if (undo.isEmpty()) {
            table.begin()
            broken = false
        }
        val frame = LinkedHashMap<String, DocRow?>()
        undo.add(frame)
        var done = false
        try {
            block().also {
                check(!(broken && undo.size == 1)) { "a rollback failed" }
                done = true
            }
        } finally {
            close(frame, done)
        }
    }

    private fun close(frame: Map<String, DocRow?>, done: Boolean) {
        // Not `removeLast`: on Android that can bind to a method older versions lack.
        undo.removeAt(undo.lastIndex)
        val parent = undo.lastOrNull()
        when {
            parent == null -> table.end(done)
            done -> for ((id, before) in frame) if (id !in parent) parent[id] = before
            else -> {
                var restored = false
                try {
                    for ((id, before) in frame) if (before == null) table.delete(id) else table.write(before)
                    restored = true
                } finally {
                    if (!restored) broken = true
                }
            }
        }
    }

    override fun read(id: String): DocRow? = lock.withLock { table.read(id) }

    override fun readAll(): List<DocRow> = lock.withLock { table.readAll() }

    override fun write(row: DocRow): Unit = transaction {
        remember(row.id)
        table.write(row)
    }

    override fun delete(ids: Collection<String>): Unit = transaction {
        for (id in ids) {
            remember(id)
            table.delete(id)
        }
    }

    private fun remember(id: String) {
        val frame = undo.last()
        if (id !in frame) frame[id] = table.read(id)
    }
}
