// The rules of which edit wins (port of `packages/core/src/store/{documents,documentSync}.ts`).
package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.link.docs.DocBody
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.docs.ParsedDoc
import com.areimel.quest3hud.link.wire.WireDoc
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.locks.ReentrantLock

/** Below any link time (September 2001): such a revision was counted up from 0. */
private const val FIRST_LINK_TIME = 1_000_000_000_000L

sealed interface DocChange {
    val id: String

    data class Put(override val id: String, val body: DocBody) : DocChange
    data class Delete(override val id: String) : DocChange
}

/** A plain sentence, shown to the owner. */
class Refused(message: String) : Exception(message)

sealed interface ApplyResult {
    val id: String
    val rev: Revision

    data class Applied(override val id: String, override val rev: Revision) : ApplyResult
    data class Ignored(override val id: String, override val rev: Revision) : ApplyResult
    /** A delete that cannot be carried out: the copy kept has the newer revision `rev`. */
    data class Kept(override val id: String, override val rev: Revision) : ApplyResult
    data class Rejected(override val id: String, override val rev: Revision, val code: String, val message: String) : ApplyResult
}

/** The rules of which edit wins, over a [DocStore]. */
class Documents(
    private val store: DocStore,
    private val deviceId: String,
    private val history: SyncHistory,
    private val linkNow: () -> Long,
) {
    /** For a phone whose history is not kept. */
    constructor(store: DocStore, deviceId: String, linkNow: () -> Long) :
        this(store, deviceId, MemorySyncHistory(), linkNow)

    private class Change(val ids: List<String>, val local: Boolean)

    private val lock = ReentrantLock()
    private val listeners = CopyOnWriteArrayList<(List<String>, Boolean) -> Unit>()
    private val unannounced = mutableListOf<Change>() // guarded by lock

    /** Read once: edits run inside store transactions. */
    @Volatile
    private var everSynced = history.everSynced
    private var unread = history.unreadIds // guarded by lock

    /** The first sync with a headset is done: local edits now carry link time. */
    fun markSynced(): Unit = exclusive {
        // Written every time: a write that was lost is made good by the next sync.
        history.everSynced = true
        everSynced = true
    }

    fun seed(): Unit = transaction {
        if (store.readAll().isEmpty()) {
            for ((id, body) in Defaults.documents()) store.write(DocRow(id, PLACEHOLDER_REVISION, textOf(body)))
        }
    }

    /** Null when the id is not stored or is a tombstone. */
    fun get(id: String): DocBody? = transaction { store.read(id)?.let(::bodyOf) }

    /** Placeholders and tombstones included. */
    fun row(id: String): DocRow? = transaction { store.read(id) }

    fun list(kind: String): List<DocBody> = transaction { store.liveRows(kind).mapNotNull(::bodyOf) }

    /** All changes succeed or none do. Returns the ids that changed. */
    fun commit(changes: List<DocChange>): List<String> = exclusive {
        val ids = store.transaction { changes.filter(::applyLocal).map { it.id } }.distinct()
        announce(ids, local = true)
        ids
    }

    /** A re-entrant lock for read-then-commit. Listeners hear of its changes once it is released. */
    fun <T> exclusive(block: () -> T): T {
        var due = emptyList<Change>()
        lock.lock()
        try {
            return block()
        } finally {
            if (lock.holdCount == 1) {
                due = unannounced.toList()
                unannounced.clear()
            }
            lock.unlock()
            for (change in due) listeners.forEach { it(change.ids, change.local) }
        }
    }

    /**
     * Every document and tombstone to tell the peer about; forgets old tombstones. Given the peer's
     * manifest, revisions it would refuse as too far ahead are first replaced (6.5).
     */
    fun manifest(peer: Map<String, Revision>?): Map<String, ManifestEntry> = transaction {
        val now = linkNow()
        val manifest = LinkedHashMap<String, ManifestEntry>()
        for (row in store.readAll()) {
            if (row.rev == PLACEHOLDER_REVISION) continue
            val newer = peer?.let { repaired(row.rev, it[row.id], now, deviceId) }
            if (newer != null) store.write(row.copy(rev = newer))
            manifest[row.id] = ManifestEntry(newer ?: row.rev, row.body == null)
        }
        // A delete stamped low (12.1) has a counter, not a time: it has no age.
        val expired = tombstonesToDrop(manifest.filterValues { it.rev.t >= FIRST_LINK_TIME }, now)
        store.delete(expired)
        manifest.keys.removeAll(expired.toSet())
        manifest
    }

    /** In sending order. Unknown ids and placeholders are left out. */
    fun readForSend(ids: Collection<String>): List<WireDoc> = transaction {
        ids.distinct().mapNotNull { id ->
            val row = store.read(id)?.takeIf { it.rev != PLACEHOLDER_REVISION } ?: return@mapNotNull null
            val text = row.body ?: return@mapNotNull WireDoc(id, row.rev, null, deleted = true)
            parseJson(text)?.let { WireDoc(id, row.rev, it, deleted = false) }
        }.sortedWith(Ids.sendOrder)
    }

    /** Applies a received message. One result per document, in applying order. */
    fun applyRemote(docs: List<WireDoc>): List<ApplyResult> = exclusive {
        val results = docs.sortedWith(Ids.applyOrder).map { doc ->
            // One transaction each, so that a failed write loses only its own document.
            try {
                store.transaction { applyOne(doc) }
            } catch (e: Exception) {
                ApplyResult.Rejected(doc.id, doc.rev, "storage-failed", "could not be saved")
            }
        }
        announce(results.filterIsInstance<ApplyResult.Applied>().map { it.id }, local = false)
        announce(results.filterIsInstance<ApplyResult.Kept>().map { it.id }, local = true)
        noteUnread(docs.filterNot { it.deleted }.map { it.id }.toSet(), results)
        results
    }

    private fun noteUnread(upserts: Set<String>, results: List<ApplyResult>) {
        val (refused, taken) = results.partition { it is ApplyResult.Rejected }
        val missed = refused.map { it.id }.filter { it in upserts && holdsNothingNewer(it) }
        val next = unread - taken.map { it.id }.toSet() + missed
        // Written also when a refusal changes nothing, in case the last write was lost.
        if (next == unread && refused.isEmpty()) return
        unread = next
        history.unreadIds = next
    }

    /** A stored document whose edits must not beat one the headset already has. */
    private fun holdsNothingNewer(id: String): Boolean {
        val row = store.transaction { store.read(id) } ?: return false
        return !everSynced || row.rev == PLACEHOLDER_REVISION
    }

    /** After the first complete sync (6.3): removes the untouched note lists, unless there is no other. */
    fun dropPlaceholderNoteLists(): Unit = exclusive {
        val ids = store.transaction {
            val (untouched, edited) = store.liveRows("notes").partition { it.rev == PLACEHOLDER_REVISION }
            val gone = if (edited.isEmpty()) emptyList() else untouched.map { it.id }
            store.delete(gone)
            gone
        }
        // Not local, so that nothing is sent for them; screens still refresh.
        announce(ids, local = false)
    }

    /** Listeners return at once. `local` is false for received documents. */
    fun onChange(listener: (ids: List<String>, local: Boolean) -> Unit): AutoCloseable {
        listeners.add(listener)
        return AutoCloseable { listeners.remove(listener) }
    }

    private fun <T> transaction(block: () -> T): T = exclusive { store.transaction(block) }

    private fun announce(ids: List<String>, local: Boolean) {
        if (ids.isNotEmpty()) unannounced.add(Change(ids, local))
    }

    private fun textOf(body: DocBody): String = DocumentCodec.write(DocumentCodec.clean(body)).toString()

    private fun bodyOf(row: DocRow): DocBody? =
        row.body?.let { (DocumentCodec.parse(row.id, parseJson(it)) as? ParsedDoc.Ok)?.body }

    /** The text to store, null for a delete; throws [Refused] when the change is not allowed. */
    private fun allowedText(change: DocChange): String? {
        val doc = Ids.parse(change.id)
        if (doc == null || !isServed(change.id, Contract.phoneDocumentKinds)) throw Refused("Unknown document id.")
        return when (change) {
            is DocChange.Delete -> {
                if (!isDeletableId(change.id)) throw Refused("The ${doc.kind} cannot be deleted.")
                if (isShippedProfileDoc(change.id)) throw Refused("A built-in profile cannot be deleted.")
                if (store.isLastNoteList(change.id)) throw Refused("The last note list cannot be deleted.")
                null
            }
            is DocChange.Put -> {
                val text = textOf(change.body)
                val parsed = DocumentCodec.parse(change.id, parseJson(text))
                if (parsed is ParsedDoc.Rejected) throw Refused("This could not be saved (${parsed.message}).")
                if (store.clashesInCase(change.id)) throw Refused("Another profile has this id in different letter case.")
                text
            }
        }
    }

    /** False when nothing changed, which makes no revision. */
    private fun applyLocal(change: DocChange): Boolean {
        val text = allowedText(change)
        val previous = store.read(change.id)
        // Compared as JSON, which ignores key order.
        if (previous?.body?.let(::parseJson) == text?.let(::parseJson)) return false
        // Until the first sync, and over a version of the headset's never taken, the lowest
        // revisions: they beat untouched content only (protocol 12).
        val at = if (everSynced && change.id !in unread) linkNow() else 0
        store.write(DocRow(change.id, nextRevision(at, deviceId, previous?.rev), text))
        return true
    }

    private fun applyOne(doc: WireDoc): ApplyResult {
        val id = doc.id
        val rev = doc.rev
        fun reject(code: String, message: String) = ApplyResult.Rejected(id, rev, code, message)

        if (Ids.parse(id) == null) return reject("unknown-kind", "unknown document id")
        if (!isServed(id, Contract.phoneDocumentKinds)) return reject("unknown-kind", "kind not served")
        var text: String? = null
        if (!doc.deleted) {
            when (val parsed = DocumentCodec.parse(id, doc.body)) {
                is ParsedDoc.Rejected -> return reject(parsed.code, parsed.message)
                is ParsedDoc.Ok -> text = DocumentCodec.write(parsed.body).toString()
            }
            if (store.clashesInCase(id)) return reject("conflict", "id: differs only in case")
        }

        val local = store.read(id)
        val now = linkNow()
        val held = local?.let { ManifestEntry(it.rev, it.body == null) }
        when (classify(held, id, ManifestEntry(rev, doc.deleted), now)) {
            Decision.INVALID -> return reject("invalid", "revision or delete not allowed")
            Decision.IGNORE -> return ApplyResult.Ignored(id, rev)
            Decision.APPLY -> Unit
        }
        if (text == null && (isShippedProfileDoc(id) || store.isLastNoteList(id))) {
            // An untouched shipped profile is no document, so there is nothing to send back.
            val kept = local?.body ?: return ApplyResult.Ignored(id, rev)
            val newer = nextRevision(now, deviceId, rev)
            store.write(DocRow(id, newer, kept))
            return ApplyResult.Kept(id, newer)
        }
        store.write(DocRow(id, rev, text))
        return ApplyResult.Applied(id, rev)
    }
}
