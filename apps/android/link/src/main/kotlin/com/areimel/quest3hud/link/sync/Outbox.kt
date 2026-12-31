// What the phone sends as `sync.docs`: numbering, size rules, acks, and the documents the headset
// refused (protocol 7.3 to 7.5). Not thread-safe: the session calls it under its mutex.
package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.wire.RejectedDoc
import com.areimel.quest3hud.link.wire.SyncDocs
import com.areimel.quest3hud.link.wire.SyncReject
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.coroutines.CoroutineScope

/** How many refused documents are remembered; the oldest go first. */
internal const val MAX_REJECTED = 100

private val DOCUMENT_ID = Regex(Contract.DOCUMENT_ID_PATTERN)

/** The id and code as they may be logged: nothing the peer made up. */
internal fun logged(id: String, code: String): String =
    "${if (DOCUMENT_ID.matches(id)) id else "?"} (${if (code in Contract.rejectCodes) code else "?"})"

internal class Outbox(
    private val scope: CoroutineScope,
    private val send: (SyncDocs) -> Unit,
    private val log: LinkLog,
    private val ackOverdue: suspend (seq: Int) -> Unit,
    private val rejectedChanged: () -> Unit,
) {
    private class Sent(val rev: Revision, val seq: Int)

    private val acks = mutableMapOf<Int, Countdown>()
    private val refused = LinkedHashMap<String, RejectedDoc>()

    /** The latest revision sent per id, until its message is acknowledged. Only these can be refused. */
    private val unacked = mutableMapOf<String, Sent>()
    private var seq = 0

    val rejected: List<RejectedDoc> get() = refused.values.toList()
    val pendingAcks: Int get() = acks.size

    fun awaits(seq: Int): Boolean = seq in acks

    /** Sends the groups, each within one message where the limits allow. Returns how many documents went. */
    fun send(groups: List<List<WireDoc>>): Int {
        var count = 0
        for (batch in toBatches(groups.map { group -> group.filter(::sendable) })) {
            val number = ++seq
            acks[number] = Countdown(scope, Contract.ACK_TIMEOUT_MS) { ackOverdue(number) }.also { it.restart() }
            for (doc in batch) unacked[doc.id] = Sent(doc.rev, number)
            send(SyncDocs(number, batch.sortedWith(Ids.sendOrder)))
            count += batch.size
        }
        return count
    }

    fun ack(acked: Int): Boolean {
        // A rejection comes before the ack of its message (7.4), so none is due after it.
        unacked.values.removeAll { it.seq == acked }
        val waiting = acks.remove(acked) ?: return false
        waiting.stop()
        return true
    }

    /** Ignores what was not sent at that revision, or was superseded by a later send. */
    fun reject(message: SyncReject) {
        val known = message.docs.filter { unacked[it.id]?.rev == it.rev }
        known.forEach(::refuse)
        if (known.isNotEmpty()) rejectedChanged()
    }

    /** The peer's newer version of this document was applied: nothing about ours holds any more. */
    fun applied(id: String) {
        unacked.remove(id)
        if (refused.remove(id) != null) rejectedChanged()
    }

    private fun refuse(doc: RejectedDoc) {
        refused.remove(doc.id) // so that the entry counts as the newest
        refused[doc.id] = doc
        if (refused.size > MAX_REJECTED) refused.remove(refused.keys.first())
        log.warn("Document not synced: ${logged(doc.id, doc.code)}")
    }

    /** False for a document that must not go: refused at this revision, or too large. */
    private fun sendable(doc: WireDoc): Boolean {
        if (refused[doc.id]?.rev == doc.rev) return false
        if (!doc.deleted && utf8Bytes(doc.body.toString()) > Contract.MAX_DOCUMENT_BYTES) {
            refuse(RejectedDoc(doc.id, doc.rev, "too-large", "body: too large to send"))
            rejectedChanged()
            return false
        }
        // A newer revision supersedes what was refused.
        if (refused.remove(doc.id) != null) rejectedChanged()
        return true
    }
}
