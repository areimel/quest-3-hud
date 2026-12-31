// One WebSocket: the handshake, then every message handed on in order.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.Handshake
import com.areimel.quest3hud.link.pair.Peer
import com.areimel.quest3hud.link.pair.Step
import com.areimel.quest3hud.link.pair.linkError
import com.areimel.quest3hud.link.wire.Incoming
import com.areimel.quest3hud.link.wire.LinkCodec
import com.areimel.quest3hud.link.wire.LinkMessage
import io.ktor.websocket.CloseReason
import io.ktor.websocket.DefaultWebSocketSession
import io.ktor.websocket.Frame
import io.ktor.websocket.close
import io.ktor.websocket.readText
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.util.concurrent.atomic.AtomicLong

/** How long the closing handshake may take before the socket is dropped. */
private const val CLOSE_GRACE_MS = 1000L

/** How long the socket may stay open after our close frame has gone out. */
private const val END_GRACE_MS = 2000L

/** A first sync sends every document at once, so this is well above a full store. */
private const val MAX_OUTBOUND_BYTES = 32L * Contract.MAX_MESSAGE_BYTES

/** Above the protocol's limits, so that a long message gets `too-large` rather than a bare close. */
internal const val FRAME_BEFORE_AUTH = 2L * Contract.MAX_MESSAGE_BYTES_BEFORE_AUTH
private const val FRAME_AFTER_AUTH = 2L * Contract.MAX_MESSAGE_BYTES

/** What an authenticated connection is handed to. */
internal interface LinkPeer {
    suspend fun receive(message: LinkMessage)
    fun closed()
}

/** @param drop closes the TCP socket at once */
internal class LinkConnection(
    private val socket: DefaultWebSocketSession,
    private val drop: () -> Unit,
    private val log: LinkLog,
) {
    /** A null text is the close. */
    private class Out(val text: String?, val bytes: Int, val closeCode: Int)

    private val outbox = Channel<Out>(Channel.UNLIMITED) // bounded by `waiting`
    private val waiting = AtomicLong()
    private val lock = Any()

    /** Our own close only: what the peer sends is still read, but no longer handled. */
    @Volatile
    private var closing = false

    @Volatile
    private var peer: LinkPeer? = null

    /** Done when [serve] has read the socket to its end. */
    private val ended = CompletableDeferred<Unit>()

    private val writer = socket.launch {
        try {
            for (out in outbox) {
                if (out.text == null) {
                    socket.close(CloseReason(out.closeCode.toShort(), ""))
                    break
                }
                socket.send(Frame.Text(out.text)) // suspends while the peer does not read
                waiting.addAndGet(-out.bytes.toLong())
            }
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            log.info("A link ended while sending")
        }
    }

    /** From any thread; returns at once. */
    fun send(message: LinkMessage) {
        if (closing) return
        val text = try {
            LinkCodec.write(message)
        } catch (e: Exception) {
            // A message the protocol does not allow is a fault of this program.
            log.warn("A link message could not be written: ${message.javaClass.simpleName}")
            return fail("internal")
        }
        val bytes = text.encodeToByteArray().size
        synchronized(lock) {
            if (closing) return
            if (waiting.addAndGet(bytes.toLong()) <= MAX_OUTBOUND_BYTES) {
                outbox.trySend(Out(text, bytes, 0))
                return
            }
            log.warn("The link was closed, the headset was not reading")
            while (outbox.tryReceive().isSuccess) Unit
            close(Contract.Close.INTERNAL)
        }
    }

    fun close(code: Int) {
        synchronized(lock) {
            if (closing) return
            closing = true
            outbox.trySend(Out(null, 0, code))
            outbox.close()
        }
        // Launched, because `send` closes while holding `lock`.
        socket.launch {
            peer?.closed() // the link is over, whatever the headset does with its socket
            val sent = withTimeoutOrNull(CLOSE_GRACE_MS) { writer.join() }
            if (sent == null || withTimeoutOrNull(END_GRACE_MS) { ended.await() } == null) drop()
        }
    }

    /** Waits for the socket to end; drops it if it does not. */
    suspend fun awaitClosed() {
        withTimeoutOrNull(CLOSE_GRACE_MS) { socket.coroutineContext.job.join() } ?: drop()
    }

    /** Sends the `error` message of a code, then closes with its close code. */
    fun fail(code: String) {
        if (closing) return
        val (error, closeCode) = linkError(code)
        log.warn("The link was closed with an error: $code")
        send(error)
        close(closeCode)
    }

    /**
     * Reads one message at a time and finishes it before the next, until the socket ends.
     * [accept] saves the pairing, calls `sendWelcome` and takes the connection over, or returns null.
     * [greeted] is called after a proper `hello`, and [settled] when the handshake is over.
     */
    suspend fun serve(
        handshake: Handshake,
        accept: suspend (peer: Peer, sendWelcome: () -> Unit) -> LinkPeer?,
        greeted: () -> Unit,
        settled: () -> Unit,
    ) {
        suspend fun apply(step: Step) {
            when (step) {
                is Step.Continue -> {
                    greeted()
                    send(step.send)
                }
                is Step.Refuse -> {
                    log.warn("A headset was not let in: ${step.send.code}")
                    delay(step.delayMs)
                    send(step.send)
                    close(step.closeCode)
                    settled()
                }
                is Step.Accept -> {
                    peer = accept(step.peer) {
                        socket.maxFrameSize = FRAME_AFTER_AUTH
                        send(step.send)
                    }
                    settled()
                }
            }
        }

        suspend fun handle(frame: Frame) {
            val current = peer
            if (frame !is Frame.Text) return fail("bad-message")
            if (current == null) return apply(handshake.receive(frame.readText()))
            when (val incoming = LinkCodec.read(frame.readText(), Contract.MAX_MESSAGE_BYTES)) {
                is Incoming.Message -> current.receive(incoming.message)
                is Incoming.Bad -> fail(incoming.code)
                Incoming.Ignored -> Unit
            }
        }

        suspend fun guarded(work: suspend () -> Unit) {
            try {
                work()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                // Only the type: the message could quote a document.
                log.warn("A link message could not be handled: ${e.javaClass.simpleName}")
                fail("internal")
            }
        }

        try {
            while (true) {
                // The handshake's step limit. After `welcome` the session watches for silence itself.
                val next = if (peer != null || closing) {
                    socket.incoming.receiveCatching()
                } else {
                    withTimeoutOrNull(handshake.timeoutMs) { socket.incoming.receiveCatching() }
                }
                if (next == null) {
                    guarded { apply(handshake.timedOut()) }
                    continue
                }
                val frame = next.getOrNull() ?: break
                if (!closing) guarded { handle(frame) }
            }
        } finally {
            ended.complete(Unit)
            peer?.closed()
        }
    }
}
