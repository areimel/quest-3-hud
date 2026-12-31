package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Profile
import com.areimel.quest3hud.link.docs.Shipped
import com.areimel.quest3hud.link.wire.WireDoc

/** A phone's documents on a clock the test sets, with the change events it has heard. */
abstract class DocumentsFixture {
    protected val phone = "ph_8899aabbccddeeff"
    protected val headset = "hs_0011223344556677"
    protected var now = 1798675200000L
    protected var failWrite: String? = null

    private val memory = MemoryDocStore()
    private val store = object : DocStore by memory {
        override fun write(row: DocRow) {
            check(row.id != failWrite) { "disk full" }
            memory.write(row)
        }
    }
    protected val documents = Documents(store, phone, MemorySyncHistory(everSynced = true)) { now }
    protected val events = mutableListOf<Pair<List<String>, Boolean>>()

    init {
        documents.onChange { ids, local -> events.add(ids to local) }
    }

    protected fun list(id: String, name: String = id, line: String = "line") =
        NoteList(id, name, listOf(NoteLine(line, isCheckbox = false, done = false)))

    protected fun profile(id: String): Profile = Shipped.profiles().first().copy(id = id)

    protected fun put(list: NoteList) = DocChange.Put("notes/${list.id}", list)

    protected fun rev(t: Long = now, d: String = headset) = Revision(t, d)

    protected fun incoming(list: NoteList, rev: Revision = rev()) =
        WireDoc("notes/${list.id}", rev, DocumentCodec.write(list), deleted = false)

    protected fun tombstone(id: String, rev: Revision = rev()) = WireDoc(id, rev, null, deleted = true)

    protected fun apply(vararg docs: WireDoc) = documents.applyRemote(docs.toList())

    protected fun codes(results: List<ApplyResult>) = results.map { (it as ApplyResult.Rejected).code }
}
