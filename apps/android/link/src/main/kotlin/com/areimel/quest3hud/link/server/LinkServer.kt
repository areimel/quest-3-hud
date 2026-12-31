// The one server on the local network that the headset talks to (protocol 2).
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.Handshake
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PairUri
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.RejectedDoc
import io.ktor.server.application.install
import io.ktor.server.cio.CIO
import io.ktor.server.cio.CIOApplicationEngine
import io.ktor.server.engine.EmbeddedServer
import io.ktor.server.engine.connector
import io.ktor.server.engine.embeddedServer
import io.ktor.server.routing.routing
import io.ktor.server.websocket.DefaultWebSocketServerSession
import io.ktor.server.websocket.WebSockets
import io.ktor.server.websocket.webSocket
import io.ktor.websocket.ChannelOverflow
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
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
import java.security.SecureRandom
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger

class PairedHeadset(val deviceId: String, val name: String, val secret: ByteArray, val lastSyncMs: Long?)

interface PairingStore {
    fun load(): PairedHeadset?
    fun save(headset: PairedHeadset)
    fun clear()
}

/** `code` as shown: `7K3M-9QXT`. */
class PairingOffer(val uri: String, val code: String, val expiresAtMs: Long)

data class LinkStatus(
    val listening: Boolean, val port: Int, val problem: String?, val headsetName: String?, val connected: Boolean,
    val synced: Boolean, val lastSyncMs: Long?, val rejected: List<RejectedDoc>, val offerOpen: Boolean,
)

private const val FIRST_RETRY_MS = 1000L
private const val MAX_RETRY_MS = 30_000L
private const val OFFER_POLL_MS = 500L
private const val IDLE_TIMEOUT_S = 10

private typealias Engine = EmbeddedServer<CIOApplicationEngine, CIOApplicationEngine.Configuration>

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
    /** A test seam: what the gate takes the peer's address to be. */
    private val peerAddress: (String) -> String = { it },
) {
    private val scope = CoroutineScope(
        SupervisorJob() + Dispatchers.Default +
            CoroutineExceptionHandler { _, e -> log.warn("A link task failed: ${e.javaClass.simpleName}") },
    )
    private val hub = LinkHub(documents, pairing, sensors, clock, log, scope) { publish() }
    private val random = SecureRandom()
    private val connections: MutableSet<LinkConnection> = ConcurrentHashMap.newKeySet()
    private val unauthenticated = AtomicInteger()

    /** `start`, `stop` and the retry, one at a time. */
    private val lifecycle = Mutex()

    @Volatile
    private var engine: Engine? = null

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
        engine != null, boundPort, problem, hub.headsetName, hub.connected, hub.synced, hub.lastSyncMs,
        hub.rejected, offers.current() != null,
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

    private suspend fun unwant() {
        retry?.cancel()
        retry = null
        retryDelayMs = FIRST_RETRY_MS
        problem = null
        val closing = engine
        engine = null
        hub.disconnect()
        val open = connections.toList()
        open.forEach { it.close(Contract.Close.NORMAL) }
        open.forEach { it.awaitClosed() }
        closing?.stopSuspend(100, 1000)
        publish()
    }

    private suspend fun listen(port: Int) {
        boundPort = port
        var server: Engine? = null
        try {
            server = build(port)
            server.startSuspend(wait = false)
            boundPort = server.engine.resolvedConnectors().first().port
            engine = server
            problem = null
            retryDelayMs = FIRST_RETRY_MS
            log.info("The link server is listening on port $boundPort")
        } catch (e: Exception) {
            if (e is CancellationException && e.cause == null) throw e
            server?.stopSuspend(0, 0)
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

    private fun build(port: Int): Engine = embeddedServer(
        CIO,
        configure = {
            reuseAddress = true // a port just freed by `stop` can be had again
            // CIO has no limit on accepted sockets, so one that says nothing is at least dropped soon.
            connectionIdleTimeoutSeconds = IDLE_TIMEOUT_S
            connector {
                this.host = listenHost
                this.port = port
            }
        },
    ) {
        install(WebSockets) {
            pingPeriodMillis = 0 // the protocol has its own pings (7.2)
            timeoutMillis = 1000
            maxFrameSize = FRAME_BEFORE_AUTH
            // Small, so that a slow reader on either side holds the other back.
            channels {
                incoming = bounded(1, ChannelOverflow.SUSPEND)
                outgoing = bounded(1, ChannelOverflow.SUSPEND)
            }
        }
        gate(unauthenticated, maxConnections, peerAddress)
        routing { webSocket(Contract.LINK_PATH) { serve() } }
    }

    private suspend fun DefaultWebSocketServerSession.serve() {
        val slot = call.attributes[SLOT]
        // At least the address this headset reached us on.
        val reached = call.request.local.localAddress.removePrefix("::ffff:")
        val connection = LinkConnection(this, log)
        val handshake = Handshake(
            me, offers, hub::secretOf,
            addresses = { addresses().take(Contract.MAX_PC_ADDRESSES).ifEmpty { listOf(reached) } },
            port = { boundPort },
            nonce = { ByteArray(Contract.NONCE_BYTES).also(random::nextBytes) },
        )
        connections.add(connection)
        try {
            if (engine == null) return
            connection.serve(handshake, { peer, welcome -> hub.activate(peer, connection, welcome) }, slot::release)
        } finally {
            connections.remove(connection)
            publish() // a wrong code may have locked or ended the offer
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
        PairingOffer(uri, offer.code.chunked(4).joinToString("-"), offer.expiresAtMs)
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
