package com.areimel.quest3hud.link.store

import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

/** Rows in a map, for tests and the test server. */
class MemoryDocStore : DocStore {
    private val lock = ReentrantLock()
    private val rows = LinkedHashMap<String, DocRow>()

    override fun <T> transaction(block: () -> T): T = lock.withLock {
        val before = LinkedHashMap(rows)
        var done = false
        try {
            block().also { done = true }
        } finally {
            if (!done) {
                rows.clear()
                rows.putAll(before)
            }
        }
    }

    override fun read(id: String): DocRow? = lock.withLock { rows[id] }

    override fun readAll(): List<DocRow> = lock.withLock { rows.values.toList() }

    override fun write(row: DocRow): Unit = lock.withLock { rows[row.id] = row }

    override fun delete(ids: Collection<String>): Unit = lock.withLock { rows.keys.removeAll(ids.toSet()) }
}
