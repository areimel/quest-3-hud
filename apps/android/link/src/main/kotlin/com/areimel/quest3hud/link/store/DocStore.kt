package com.areimel.quest3hud.link.store

/** One stored document. A null body is a tombstone. */
data class DocRow(val id: String, val rev: Revision, val body: String?) {
    override fun toString() = "DocRow($id)"
}

/** Rows only, no rules. Calls are synchronous, may come from any thread and are always inside `transaction`. */
interface DocStore {
    fun <T> transaction(block: () -> T): T
    fun read(id: String): DocRow?
    fun readAll(): List<DocRow>
    fun write(row: DocRow)
    fun delete(ids: Collection<String>)
}
