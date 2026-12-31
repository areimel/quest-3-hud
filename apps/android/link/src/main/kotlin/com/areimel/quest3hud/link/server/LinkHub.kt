// The one paired headset and its one live link: who is connected, what the sync engine reports,
// and everything that changes either.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.pair.Peer
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.sync.SensorFeed
import com.areimel.quest3hud.link.sync.SyncSession
import com.areimel.quest3hud.link.sync.SyncStatus
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.RejectedDoc
import com.areimel.quest3hud.link.wire.Unpair
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.job
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.security.MessageDigest
import java.util.concurrent.atomic.AtomicBoolean

internal class LinkHub(
    private val documents: Documents,
    private val pairing: PairingStore,
    private val sensors: PhoneSensors,
    private val clock: LinkClock,
    private val log: LinkLog,
    private val scope: CoroutineScope,
    private val changed: () -> Unit,
) {
    private class Live(val deviceId: String, val connection: LinkConnection, val scope: CoroutineScope) {
        var session: SyncSession? = null
        var feed: SensorFeed? = null

        @Volatile
        var synced = false

        val dropped = AtomicBoolean()
    }

    private val changes = Mutex()

    /** Guards the record, so that a late report cannot bring back a forgotten pairing. */
    private val records = Any()

    /** What [pairing] holds; this class is its only writer. */
    @Volatile
    private var record: PairedHeadset? = pairing.load()

    @Volatile
    private var live: Live? = null

    @Volatile
    var rejected: List<RejectedDoc> = emptyList()
        private set

    val headsetName: String? get() = record?.name
    val lastSyncMs: Long? get() = record?.lastSyncMs
    val connected: Boolean get() = live != null
    val synced: Boolean get() = live?.synced == true

    fun secretOf(deviceId: String): ByteArray? = record?.takeIf { it.deviceId == deviceId }?.secret?.copyOf()

    /** Whether the stored pairing is still the one this peer proved. */
    private fun samePairing(peer: Peer): Boolean {
        val stored = secretOf(peer.deviceId) ?: return false
        return MessageDigest.isEqual(stored, peer.deviceSecret)
    }

    private fun store(headset: PairedHeadset?) = synchronized(records) {
        if (headset == null) pairing.clear() else pairing.save(headset)
        record = headset
    }

    /** Ends a link's session and socket. Safe for a link that already ended. */
    private fun drop(link: Live?, code: Int) {
        if (link == null || !link.dropped.compareAndSet(false, true)) return
        synchronized(records) { if (live === link) live = null }
        link.session?.dispose()
        link.session = null
        link.feed?.stop()
        link.feed = null
        link.scope.cancel()
        link.connection.close(code)
        changed()
    }

    private fun unpairLive() {
        live?.connection?.send(Unpair)
        drop(live, Contract.Close.UNPAIRED)
    }

    private fun onSyncStatus(link: Live, report: SyncStatus) {
        synchronized(records) {
            if (live !== link) return
            link.synced = report.live
            // Stored, so that it outlives the app. Reports that only repeat the time are not written.
            val headset = record
            val at = report.lastSyncMs
            if (at != null && headset != null && headset.deviceId == link.deviceId && at != headset.lastSyncMs) {
                try {
                    store(PairedHeadset(headset.deviceId, headset.name, headset.secret, at))
                } catch (e: Exception) {
                    log.warn("The time of the last sync could not be saved")
                }
            }
            // A new session has nothing to report, so the last link's refusals stand until it has synced.
            if (report.live || report.rejected.isNotEmpty()) rejected = report.rejected.toList()
        }
        changed()
    }

    /**
     * Saves the pairing (before `welcome`, 3.4), sends `welcome` and starts the sync. Null if refused.
     *
     * @param claim false when the connection was closed to make room for another; it then changes nothing
     */
    suspend fun activate(
        peer: Peer, connection: LinkConnection, claim: () -> Boolean, sendWelcome: () -> Unit,
    ): LinkPeer? =
        changes.withLock {
            val resume = peer.mode == "resume"
            // The proof was checked before this turn. If the headset was forgotten or paired again in
            // between, the secret it proved is no longer the stored one, and it must not get in.
            if (resume && !samePairing(peer)) {
                connection.fail("unknown-device")
                return null
            }
            if (!claim()) return null
            val current = live
            if (current != null && current.deviceId != peer.deviceId) unpairLive()
            else drop(current, Contract.Close.REPLACED)

            val name = Text.flat(peer.deviceName, Contract.DEVICE_NAME_MAX_LENGTH).ifEmpty { "Headset" }
            val before = record.takeIf { resume }
            store(PairedHeadset(peer.deviceId, name, peer.deviceSecret, before?.lastSyncMs))
            if (!resume) {
                rejected = emptyList()
                clock.reset()
            }

            val linkScope = CoroutineScope(scope.coroutineContext + SupervisorJob(scope.coroutineContext.job))
            val link = Live(peer.deviceId, connection, linkScope)
            live = link
            sendWelcome()
            val send: (LinkMessage) -> Unit = { if (live === link) connection.send(it) }
            val feed = SensorFeed(sensors, clock, linkScope, send)
            val session = SyncSession(
                documents, clock, feed, linkScope, send,
                close = { code -> if (live === link) drop(link, code) },
                onStatus = { onSyncStatus(link, it) },
                // Forget on this side too (3.5), also when this link has ended meanwhile; a link of an
                // earlier pairing leaves the newer one alone. Undispatched: it queues in order.
                onUnpair = {
                    scope.launch(start = CoroutineStart.UNDISPATCHED) {
                        changes.withLock { if (samePairing(peer)) removePairing() }
                    }
                },
                log = log,
            )
            link.feed = feed
            link.session = session
            session.start()
            log.info("The headset connected: ${peer.mode} ${peer.deviceId}")
            changed()

            object : LinkPeer {
                override suspend fun receive(message: LinkMessage) {
                    if (live === link) link.session?.receive(message)
                }

                override fun closed() {
                    if (live !== link) return
                    log.info("The headset disconnected: ${link.deviceId}")
                    drop(link, Contract.Close.NORMAL)
                }
            }
        }

    private fun removePairing() {
        store(null)
        rejected = emptyList()
        changed() // link time stays until a new pairing (12.3)
    }

    suspend fun forget() = changes.withLock {
        // The record goes first, so nothing can resume while the live link is being told.
        removePairing()
        unpairLive()
    }

    suspend fun disconnect() = changes.withLock { drop(live, Contract.Close.NORMAL) }

    /** False when not connected. */
    suspend fun align(): Boolean {
        val feed = live?.feed ?: return false
        feed.align()
        return true
    }
}
