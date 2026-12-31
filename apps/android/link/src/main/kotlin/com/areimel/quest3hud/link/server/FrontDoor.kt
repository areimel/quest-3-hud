// Every TCP connection comes in here: a stranger costs little memory, for a short time, and is then
// closed for good. Ktor's own server is not used for this: it takes headers without end, and its idle
// limit closes one direction only, so a silent peer keeps its socket for as long as it likes.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.LinkLog
import io.ktor.utils.io.InternalAPI
import io.ktor.utils.io.jvm.javaio.toByteReadChannel
import io.ktor.utils.io.streams.asByteWriteChannel
import io.ktor.websocket.ChannelOverflow
import io.ktor.websocket.DefaultWebSocketSession
import io.ktor.websocket.RawWebSocket
import io.ktor.websocket.WebSocketChannelsConfig
import io.ktor.websocket.WebSocketSession
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.io.IOException
import java.io.InputStream
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.ConcurrentHashMap

/** The TypeScript server's `MAX_CONNECTIONS` (core/src/link/listener.ts). */
internal const val MAX_CONNECTIONS = 64

/** Protocol 4.1. */
private const val MAX_UNAUTHENTICATED = 8

/** For the whole head of the request, however it trickles in. */
private const val HEAD_MS = 10_000L

/** How long, and how much, is still read after the last answer: closing on unread bytes could lose it. */
private const val LINGER_MS = 1000L
private const val LINGER_BYTES = 65_536
private const val ACCEPT_RETRY_MS = 100L

/** One WebSocket, not yet known to be the headset's. */
internal class Visitor(
    val session: DefaultWebSocketSession,
    /** The address of ours it reached. */
    val localAddress: String,
    /** Closes the TCP socket at once. */
    val drop: () -> Unit,
    /** It said a proper `hello`, so it gets longer to go on. */
    val greeted: () -> Unit,
    /** Gives up its place among the unauthenticated. */
    val settled: () -> Unit,
    /**
     * It proved to be the headset: no longer counted, and never closed to make room. False when it was
     * closed for that just before.
     */
    val claim: () -> Boolean,
)

/**
 * Has the port from the start, or throws; takes connections from [start] on.
 *
 * @param peerOf the address a connection is counted under, or null to turn it away
 * @param serve runs one WebSocket to its end
 */
internal class FrontDoor(
    host: String,
    port: Int,
    maxConnections: Int,
    private val scope: CoroutineScope,
    private val log: LinkLog,
    private val peerOf: (Socket) -> String?,
    private val serve: suspend (Visitor) -> Unit,
) {
    private val listener = ServerSocket()
    private val sockets = Places(maxConnections)
    private val unauthenticated = Places(MAX_UNAUTHENTICATED)
    private val open: MutableSet<Socket> = ConcurrentHashMap.newKeySet()

    /** Reads and writes block a thread each. The IO pool grows for this; it does not use up its usual 64. */
    private val blocking = Dispatchers.IO.limitedParallelism(3 * maxConnections + 16)

    val port: Int
    private var accepting: Job? = null

    init {
        try {
            listener.reuseAddress = true // a port just freed by `close` can be had again
            listener.bind(InetSocketAddress(host, port))
        } catch (e: Exception) {
            listener.close()
            throw e
        }
        this.port = listener.localPort
    }

    fun start() {
        accepting = scope.launch(blocking) { acceptAll() }
    }

    /** Frees the port. Connections stay. */
    suspend fun close() {
        listener.close()
        accepting?.join()
    }

    /** After [close]. */
    fun dropAll() = open.forEach { it.drop() }

    private suspend fun acceptAll() {
        while (!listener.isClosed) {
            // Errors too: without memory or threads for one connection, the next may still be served.
            val socket = try {
                listener.accept()
            } catch (e: Throwable) {
                // Out of descriptors, or closed.
                if (!listener.isClosed) delay(ACCEPT_RETRY_MS)
                continue
            }
            try {
                admit(socket)
            } catch (e: Throwable) {
                log.warn("A connection could not be taken: ${e.javaClass.simpleName}")
                socket.drop()
            }
        }
    }

    private fun admit(socket: Socket) {
        val peer = peerOf(socket) ?: return turnAway(socket, Refusal.FORBIDDEN)
        val place = sockets.take(peer) { socket.drop() } ?: return turnAway(socket, Refusal.FULL)
        fun end() {
            socket.drop()
            open.remove(socket)
            place.release()
        }
        try {
            open.add(socket)
            scope.launch(blocking) {
                try {
                    receive(socket, peer, place)
                } catch (e: IOException) {
                    Unit // the peer went, or was dropped
                } finally {
                    end()
                }
            }
        } catch (e: Throwable) {
            end()
            throw e
        }
    }

    /** Without reading or waiting, so the peer may see only the close. A new socket's buffer has room for this. */
    private fun turnAway(socket: Socket, refusal: Refusal) {
        try {
            socket.getOutputStream().write(refusal.toBytes())
        } catch (e: IOException) {
            Unit
        } finally {
            socket.drop()
        }
    }

    private suspend fun receive(socket: Socket, peer: String, place: Places.Place) {
        socket.tcpNoDelay = true
        val input = socket.getInputStream().buffered()
        var waiting: Places.Place? = null
        val answer = try {
            val head = socket.within(HEAD_MS) { readHead(input) }
            val refusal = head.refusal()
            if (refusal == null) waiting = unauthenticated.take(peer) { socket.drop() }
            when {
                refusal != null -> refusal.toBytes()
                waiting == null -> Refusal.TOO_MANY_WAITING.toBytes()
                else -> head.switchToWebSocket()
            }
        } catch (e: BadHead) {
            e.refusal.toBytes()
        }
        try {
            socket.getOutputStream().write(answer)
            if (waiting != null) converse(socket, input, waiting, place)
        } finally {
            waiting?.release()
        }
        socket.linger(input)
    }

    @OptIn(InternalAPI::class) // what Ktor's own WebSocket plugin does after the upgrade
    private suspend fun converse(socket: Socket, input: InputStream, waiting: Places.Place, place: Places.Place) =
        coroutineScope {
            // Small, so that a slow reader on either side holds the other back.
            val channels = WebSocketChannelsConfig().apply {
                incoming = bounded(1, ChannelOverflow.SUSPEND)
                outgoing = bounded(1, ChannelOverflow.SUSPEND)
            }
            lateinit var raw: WebSocketSession
            val guarded = FrameGuard(input) { raw.maxFrameSize }
            raw = RawWebSocket(
                guarded.toByteReadChannel(blocking), socket.getOutputStream().asByteWriteChannel(),
                FRAME_BEFORE_AUTH, masking = false, coroutineContext, channels,
            )
            // No pings: the protocol has its own (7.2).
            val session = DefaultWebSocketSession(raw, pingIntervalMillis = 0, channelsConfig = channels)
            session.start()
            var ended = false
            try {
                serve(
                    Visitor(
                        session, socket.localAddress.hostAddress.orEmpty(),
                        drop = { socket.drop() },
                        greeted = {
                            waiting.greeted()
                            place.greeted()
                        },
                        settled = { waiting.release() },
                        claim = { waiting.release() && place.release() },
                    ),
                )
                // The last frames, such as the answer to a close, may still be on their way out.
                ended = withTimeoutOrNull(LINGER_MS) {
                    session.coroutineContext.job.join()
                    raw.flush()
                    socket.shutdownOutput()
                    raw.coroutineContext.job.join()
                } != null
            } finally {
                if (!ended) {
                    raw.cancel()
                    socket.drop() // ends a read or write that blocks a thread, which cancelling does not
                }
            }
        }

    /** Drops the socket if [work], which blocks, takes longer. */
    private suspend fun <T> Socket.within(limitMs: Long, work: () -> T): T = coroutineScope {
        val deadline = launch {
            delay(limitMs)
            drop()
        }
        try {
            work()
        } finally {
            deadline.cancel()
        }
    }

    private suspend fun Socket.linger(input: InputStream) {
        if (!isOutputShutdown) shutdownOutput()
        within(LINGER_MS) {
            val rest = ByteArray(4096)
            var left = LINGER_BYTES
            while (left > 0) {
                val count = input.read(rest)
                if (count < 0) break
                left -= count
            }
        }
    }
}

private fun Socket.drop() {
    try {
        close()
    } catch (e: IOException) {
        Unit
    }
}
