// The phone's side of a link after the handshake (protocol 7, 9, 12). No sockets: the server
// feeds `receive` and writes what `send` gets. Ported from packages/core/src/sync/session.ts.
package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.store.ApplyResult
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.store.diffManifests
import com.areimel.quest3hud.link.wire.LinkError
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.Ping
import com.areimel.quest3hud.link.wire.Pong
import com.areimel.quest3hud.link.wire.RejectedDoc
import com.areimel.quest3hud.link.wire.SensorsSub
import com.areimel.quest3hud.link.wire.SyncAck
import com.areimel.quest3hud.link.wire.SyncDocs
import com.areimel.quest3hud.link.wire.SyncDone
import com.areimel.quest3hud.link.wire.SyncManifest
import com.areimel.quest3hud.link.wire.SyncReject
import com.areimel.quest3hud.link.wire.Unpair
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.job
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/** Local changes wait for this much quiet (7.3). */
internal const val COALESCE_MS = 250L

data class SyncStatus(val live: Boolean, val lastSyncMs: Long?, val rejected: List<RejectedDoc>)

/**
 * One authenticated link, from the manifest on. `send` and `onStatus` must not block: they run
 * under the lock that [dispose] takes.
 */
class SyncSession(
    private val documents: Documents,
    private val clock: LinkClock,
    private val feed: SensorFeed,
    scope: CoroutineScope,
    private val send: (LinkMessage) -> Unit,
    private val close: (code: Int) -> Unit,
    private val onStatus: (SyncStatus) -> Unit,
    private val onUnpair: () -> Unit,
    private val log: LinkLog,
) {
    /** Every timer of this link; [dispose] cancels it. */
    private val timers = SupervisorJob(scope.coroutineContext.job)
    private val own = CoroutineScope(scope.coroutineContext + timers)

    private val gate = Any()
    @Volatile private var ended = false

    /** Work that reads the store and sends runs one piece at a time, so messages keep their order. */
    private val order = Mutex()
    private val changes = ChangeQueue()
    private val silence = Countdown(own, Contract.DEAD_AFTER_MS) { fail("timeout", "Nothing was received.") }
    private val quiet = Countdown(own, COALESCE_MS) { flush() }
    private val outbox = Outbox(own, ::emit, log, ::ackOverdue, ::report)
    private var subscription: AutoCloseable? = null

    @Volatile private var collecting = false // from the moment our manifest is read
    private var sentDone = false
    private var receivedDone = false
    private var live = false
    private var lastSyncMs: Long? = null
    /** How far link time moved on this link before the manifests, and the timer stored when it did. */
    private var clockMovedMs = 0L
    private var timerBeforeMove: Revision? = null

    /** Once, right after `welcome` was sent. */
    fun start() {
        if (ended) return
        clock.newConnection()
        subscription = documents.onChange { ids, local ->
            // Remote changes are never echoed; edits before our manifest is read are part of it.
            if (local && collecting && !ended) {
                changes.add(ids)
                quiet.restart()
            }
        }
        silence.restart()
        report()
    }

    /** Every later message, in arrival order; await each before the next. */
    suspend fun receive(message: LinkMessage) {
        if (ended) return
        silence.restart()
        guarded { handle(message) }
    }

    fun dispose() {
        synchronized(gate) {
            if (ended) return
            ended = true
        }
        timers.cancel()
        subscription?.close()
        feed.stop()
    }

    private suspend fun handle(message: LinkMessage) {
        when (message) {
            is Ping -> {
                onClock(message.linkMs)
                emit(Pong(message.sentMs, clock.ownNow()))
            }
            is SyncManifest -> locked {
                answerManifest(message)
                completeSync()
            }
            is SyncDocs -> locked { apply(message) }
            is SyncDone -> locked {
                receivedDone = true
                completeSync()
            }
            is SyncAck -> locked { if (outbox.ack(message.seq) && live && outbox.pendingAcks == 0) synced() }
            is SyncReject -> locked { outbox.reject(message) }
            is SensorsSub -> feed.subscribe(message)
            is Unpair -> unpaired()
            is LinkError -> {
                val code = message.code.takeIf { it in Contract.errorCodes } ?: "?"
                log.warn("The headset reported an error: $code")
            }
            // Handshake messages and those only the phone sends.
            else -> Unit
        }
    }

    private fun onClock(linkMs: Long?) {
        val before = clock.offsetMs
        clock.onPing(linkMs)
        val moved = clock.offsetMs - before
        if (collecting || moved == 0L) return
        if (clockMovedMs == 0L) timerBeforeMove = documents.row(TIMER_DOC_ID)?.rev
        clockMovedMs += moved
    }

    private fun answerManifest(message: SyncManifest) {
        if (collecting) return log.warn("A second manifest was ignored.")
        collecting = true
        timerBeforeMove?.let { documents.rebaseTimer(clockMovedMs, it, message.docs[TIMER_DOC_ID]) }
        val mine = documents.manifest(message.docs) // only ever the kinds the phone serves
        emit(SyncManifest(mine.mapValues { it.value.rev }))
        val docs = documents.readForSend(diffManifests(mine, message.docs).send)
        val count = outbox.send(docs.map { listOf(it) })
        emit(SyncDone(count))
        sentDone = true
        log.info("Sent the documents the headset lacked: $count")
    }

    private fun completeSync() {
        if (live || !sentDone || !receivedDone || ended) return
        documents.dropPlaceholderNoteLists()
        documents.markSynced()
        live = true
        synced()
    }

    private fun apply(message: SyncDocs) {
        val results = applyRemote(message.docs) // refuses the kinds the phone does not serve
        // What we had sent or had refused of these is outdated now.
        for (result in results) if (result is ApplyResult.Applied) outbox.applied(result.id)
        val rejected = results.filterIsInstance<ApplyResult.Rejected>().map {
            RejectedDoc(it.id, it.rev, it.code, it.message.take(Contract.MAX_REJECT_MESSAGE_LENGTH))
        }
        for (doc in rejected) log.warn("Rejected a document: ${logged(doc.id, doc.code)}")
        if (rejected.isNotEmpty()) emit(SyncReject(message.seq, rejected))
        emit(SyncAck(message.seq))
        if (live) synced()
    }

    /** A refused delete raises a local change from inside this, which sends the copy back. */
    private fun applyRemote(docs: List<WireDoc>): List<ApplyResult> = try {
        documents.applyRemote(docs)
    } catch (e: Exception) {
        log.warn("Could not save documents: ${e.javaClass.simpleName}")
        docs.map { ApplyResult.Rejected(it.id, it.rev, "storage-failed", "could not be saved") }
    }

    private suspend fun flush(): Unit = guarded {
        locked {
            val groups = changes.take()
            if (groups.isEmpty()) return@locked
            val docs = documents.readForSend(groups.flatten())
            outbox.send(groups.map { ids -> docs.filter { it.id in ids } })
        }
    }

    private suspend fun ackOverdue(seq: Int): Unit = guarded {
        val overdue = order.withLock { outbox.awaits(seq) }
        if (overdue) {
            log.warn("No acknowledgement in time for message $seq")
            fail("timeout", "No acknowledgement in time.")
        }
    }

    private suspend fun locked(work: () -> Unit) = order.withLock { if (!ended) work() }

    private suspend fun guarded(work: suspend () -> Unit) {
        try {
            work()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Throwable) {
            if (ended) return
            // Only the type: a message could quote a document.
            log.warn("Sync failed: ${e.javaClass.simpleName}")
            fail("internal", "Sync failed on the phone.")
        }
    }

    private fun emit(message: LinkMessage) {
        synchronized(gate) { if (!ended) send(message) }
    }

    private fun report() {
        synchronized(gate) { if (!ended) onStatus(SyncStatus(live, lastSyncMs, outbox.rejected)) }
    }

    private fun synced() {
        lastSyncMs = clock.now()
        report()
    }

    private fun fail(code: String, message: String) {
        emit(LinkError(code, message))
        end(Contract.errorCloseCodes.getValue(code))
    }

    private fun end(code: Int) {
        if (ended) return
        dispose()
        close(code)
    }

    private fun unpaired() {
        if (ended) return
        // Disposed first, so that an `onUnpair` which disposes cannot lose the close code.
        dispose()
        onUnpair()
        close(Contract.Close.UNPAIRED)
    }
}
