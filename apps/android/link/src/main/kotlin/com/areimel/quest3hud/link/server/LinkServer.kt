// The one server on the local network that the headset talks to (protocol 2).
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.Handshake
import com.areimel.quest3hud.link.pair.LocalNetwork
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PairUri
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.RejectedDoc
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.net.BindException
import java.net.Inet4Address
import java.net.Socket
import java.security.SecureRandom
import java.util.concurrent.ConcurrentHashMap

class PairedHeadset(val deviceId: String, val name: String, val secret: ByteArray, val lastSyncMs: Long?)

interface PairingStore {
    fun load(): PairedHeadset?
    fun save(headset: PairedHeadset)
    fun clear()
}

/** `code` as shown: `7K3M-9QXT`. */
class PairingOffer(
    val uri: String, val code: String, val expiresAtMs: Long,
    /** The addresses `uri` was built from, best first; empty when there was none. */
    val addresses: List<String> = emptyList(),
)

data class LinkStatus(
    val listening: Boolean, val port: Int, val problem: String?, val headsetName: String?, val connected: Boolean,
    val synced: Boolean, val lastSyncMs: Long?, val rejected: List<RejectedDoc>, val offerOpen: Boolean,
    /** The open offer's typed code has used its three tries; its QR code still works (protocol 3.1). */
    val codeLocked: Boolean = false,
)

private const val FIRST_RETRY_MS = 1000L
private const val MAX_RETRY_MS = 30_000L
private const val OFFER_POLL_MS = 500L

class LinkServer(
    private val me: PhoneIdentity,
    documents: Documents,
    pairing: PairingStore,
    sensors: PhoneSensors,
    clock: LinkClock,
    private val addresses: () -> List<String>,
    private val offers: OfferBook,
    private val log: LinkLog,
    private val listenHost: String = "0.0.0.0",
    private val maxConnections: Int = MAX_CONNECTIONS,
    /** A test seam: what the server takes the peer's address to be. */
    private val peerAddress: (String) -> String = { it },
) {
    private val scope = CoroutineScope(
        SupervisorJob() + Dispatchers.Default +
            CoroutineExceptionHandler { _, e -> log.warn("A link task failed: ${e.javaClass.simpleName}") },
    )
    private val hub = LinkHub(documents, pairing, sensors, clock, log, scope) { publish() }
    private val random = SecureRandom()
    private val connections: MutableSet<LinkConnection> = ConcurrentHashMap.newKeySet()
    private val offered = OfferedAddresses(addresses)

    /** `start`, `stop` and the retry, one at a time. */
    private val lifecycle = Mutex()

    @Volatile
    private var door: FrontDoor? = null

    @Volatile
    private var boundPort = Contract.DEFAULT_PORT

    @Volatile
    private var problem: String? = null
    private var retry: Job? = null
    private var retryDelayMs = FIRST_RETRY_MS
    private var offerWatch: Job? = null

    private val state = MutableStateFlow(snapshot())
    val status: StateFlow<LinkStatus> = state.asStateFlow()

    private fun snapshot() = LinkStatus(
        door != null, boundPort, problem, hub.headsetName, hub.connected, hub.synced, hub.lastSyncMs,
        hub.rejected, offers.current() != null,
        codeLocked = synchronized(offers) { offers.current() != null && offers.codeLocked() },
    )

    @Synchronized
    private fun publish() {
        state.value = snapshot()
    }

    /** A port that cannot be had shows in `status` and is tried again, never another one. */
    suspend fun start(port: Int = Contract.DEFAULT_PORT): Unit = withContext(Dispatchers.IO) {
        lifecycle.withLock {
            unwant()
            listen(port)
        }
    }

    suspend fun stop(): Unit = withContext(Dispatchers.IO) {
        lifecycle.withLock {
            cancelPairing()
            unwant()
        }
    }

    /** To the end once begun: a caller that gives up must not leave connections nobody knows of. */
    private suspend fun unwant() = withContext(NonCancellable) {
        retry?.cancel()
        retry = null
        retryDelayMs = FIRST_RETRY_MS
        problem = null
        val closing = door
        door = null
        closing?.close() // the port first, whatever the links do
        hub.disconnect()
        val open = ArrayList(connections) // `toList` fails when the last one ends meanwhile
        open.forEach { it.close(Contract.Close.NORMAL) }
        coroutineScope { open.forEach { launch { it.awaitClosed() } } }
        closing?.dropAll()
        publish()
    }

    private fun listen(port: Int) {
        boundPort = port
        try {
            val opened = FrontDoor(listenHost, port, maxConnections, scope, log, ::peerOf, ::serve)
            boundPort = opened.port
            door = opened
            opened.start()
            problem = null
            retryDelayMs = FIRST_RETRY_MS
            log.info("The link server is listening on port $boundPort")
        } catch (e: Exception) {
            problem = if (generateSequence<Throwable>(e) { it.cause }.any { it is BindException }) {
                "Port $port is in use by another program."
            } else {
                "The app could not listen on port $port."
            }
            log.warn("The link server could not listen on port $port")
            val wait = retryDelayMs
            retryDelayMs = (wait * 2).coerceAtMost(MAX_RETRY_MS)
            retry = scope.launch(Dispatchers.IO) {
                delay(wait)
                lifecycle.withLock {
                    ensureActive() // cancelled by a `start` or `stop` that came first
                    listen(port)
                }
            }
        }
        publish()
    }

    /** Who is asking, or null for one the server does not talk to (protocol 2). */
    private fun peerOf(socket: Socket): String? {
        val peer = (socket.inetAddress as? Inet4Address)?.hostAddress?.let(peerAddress) ?: return null
        val local = socket.localAddress
        return peer.takeIf {
            LocalNetwork.isLocalAddress(it) && (local.isLoopbackAddress || local.hostAddress.orEmpty() in offered)
        }
    }

    private suspend fun serve(visitor: Visitor) {
        val connection = LinkConnection(visitor.session, visitor.drop, log)
        val handshake = Handshake(
            me, offers, hub::secretOf,
            // At least the address this headset reached us on.
            addresses = { addresses().take(Contract.MAX_PC_ADDRESSES).ifEmpty { listOf(visitor.localAddress) } },
            port = { boundPort },
            nonce = { ByteArray(Contract.NONCE_BYTES).also(random::nextBytes) },
        )
        connections.add(connection)
        try {
            if (door == null) return
            connection.serve(
                handshake,
                { peer, welcome -> hub.activate(peer, connection, visitor.claim, welcome) },
                visitor.greeted,
            ) {
                visitor.settled()
                publish() // a wrong code may have locked or ended the offer
            }
        } finally {
            connections.remove(connection)
            publish()
        }
    }

    /** Replaces any earlier offer. */
    suspend fun startPairing(): PairingOffer = withContext(Dispatchers.Default) {
        val offer = offers.create() // runs PBKDF2
        // With no address there is nothing a QR code could say; the UI has its network state for that.
        val found = addresses().take(Contract.MAX_PC_ADDRESSES_IN_QR)
        val uri = if (found.isEmpty()) "" else PairUri.build(found, boundPort, me.deviceId, me.name(), offer.secret)
        offerWatch?.cancel()
        offerWatch = scope.launch {
            // Ends by use, expiry or cancel.
            while (offers.current() != null) delay(OFFER_POLL_MS)
            publish()
        }
        publish()
        PairingOffer(uri, offer.code.chunked(4).joinToString("-"), offer.expiresAtMs, found)
    }

    fun cancelPairing() {
        offerWatch?.cancel()
        offers.cancel()
        publish()
    }

    suspend fun forget(): Unit = withContext(Dispatchers.IO) { hub.forget() }

    /** False when not connected. */
    suspend fun align(): Boolean = hub.align()
}
