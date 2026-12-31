// The phone's half of the handshake (protocol 4): hello -> challenge, auth -> welcome, as
// packages/core/src/link/handshake.ts. Knows nothing of sockets. Nothing here is logged, and no
// message says which part of a proof was wrong.
package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.wire.Auth
import com.areimel.quest3hud.link.wire.Challenge
import com.areimel.quest3hud.link.wire.Hello
import com.areimel.quest3hud.link.wire.Incoming
import com.areimel.quest3hud.link.wire.LinkCodec
import com.areimel.quest3hud.link.wire.LinkError
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.Welcome

class PhoneIdentity(val deviceId: String, val name: () -> String, val appVersion: String)

class Peer(val mode: String, val deviceId: String, val deviceName: String, val deviceSecret: ByteArray)

sealed interface Step {
    data class Continue(val send: LinkMessage) : Step

    /** Save the peer before sending `welcome` (3.4). */
    class Accept(val send: Welcome, val peer: Peer) : Step
    data class Refuse(val send: LinkError, val closeCode: Int, val delayMs: Long) : Step
}

/** Protocol 4.1. */
private const val WRONG_PROOF_DELAY_MS = 1000L

private val messages = mapOf(
    "bad-message" to "The message was not expected.",
    "version-unsupported" to "Update the app on the phone or the headset.",
    "pairing-closed" to "Start pairing on the phone first.",
    "code-locked" to "Too many tries. Show a new code on the phone.",
    "bad-proof" to "The proof was wrong.",
    "unknown-device" to "The phone does not know this headset.",
    "timeout" to "The headset did not answer in time.",
    "too-large" to "The message is too large.",
    "internal" to "Something went wrong on the phone.",
)

/** The error message and close code of an error code. */
fun linkError(code: String): Pair<LinkError, Int> =
    LinkError(code, messages.getValue(code)) to Contract.errorCloseCodes.getValue(code)

private fun refuse(code: String, delayMs: Long = 0, extra: (LinkError) -> LinkError = { it }): Step.Refuse {
    val (error, closeCode) = linkError(code)
    return Step.Refuse(extra(error), closeCode, delayMs)
}

/** The phone's half of protocol section 4, for one connection. Not thread-safe. */
class Handshake(
    private val me: PhoneIdentity,
    private val offers: OfferBook,
    private val secretOf: (deviceId: String) -> ByteArray?,
    private val addresses: () -> List<String>,
    private val port: () -> Int,
    private val nonce: () -> ByteArray,
) {
    private class Challenged(
        val hello: Hello, val version: Int, val pcNonce: ByteArray, val ikm: ByteArray,
        /** Set in the pairing modes. */
        val offer: Offer?,
    )

    private var challenged: Challenged? = null
    private var finished = false

    /** How long to wait for the next message. */
    val timeoutMs: Long
        get() = if (challenged != null) Contract.AUTH_TIMEOUT_MS else Contract.HANDSHAKE_STEP_TIMEOUT_MS

    fun receive(text: String): Step =
        when (val incoming = LinkCodec.read(text, Contract.MAX_MESSAGE_BYTES_BEFORE_AUTH)) {
            is Incoming.Message -> receive(incoming.message)
            is Incoming.Bad -> end(refuse(incoming.code))
            // Before `welcome` only the expected type is allowed (4.1).
            Incoming.Ignored -> end(refuse("bad-message"))
        }

    internal fun receive(message: LinkMessage): Step {
        if (finished) return refuse("bad-message")
        val state = challenged
        val step = when {
            state == null && message is Hello -> onHello(message)
            state != null && message is Auth -> onAuth(state, message.proof)
            else -> refuse("bad-message")
        }
        return if (step is Step.Continue) step else end(step)
    }

    fun timedOut(): Step = end(refuse("timeout"))

    private fun end(step: Step): Step {
        finished = true
        return step
    }

    private fun onHello(hello: Hello): Step {
        if (hello.protocolMin > hello.protocolMax || hello.mode !in Contract.handshakeModes) return refuse("bad-message")
        val version = minOf(hello.protocolMax, Contract.PROTOCOL_VERSION)
        if (version < maxOf(hello.protocolMin, Contract.PROTOCOL_MIN_VERSION)) {
            return refuse("version-unsupported") {
                it.copy(protocolMin = Contract.PROTOCOL_MIN_VERSION, protocolMax = Contract.PROTOCOL_VERSION)
            }
        }

        var offer: Offer? = null
        val ikm = if (hello.mode == "resume") {
            secretOf(hello.deviceId) ?: return refuse("unknown-device")
        } else {
            val open = offers.current() ?: return refuse("pairing-closed")
            if (hello.mode == "pair-code" && offers.codeLocked()) return refuse("code-locked")
            offer = open
            if (hello.mode == "pair-code") open.codeKey else open.secret
        }

        val pcNonce = nonce()
        challenged = Challenged(hello, version, pcNonce, ikm, offer)
        return Step.Continue(
            Challenge(
                protocol = version,
                pcId = me.deviceId,
                pcName = me.name(),
                nonce = Crypto.toBase64url(pcNonce),
                codeSalt = offer?.takeIf { hello.mode == "pair-code" }?.let { Crypto.toBase64url(it.codeSalt) },
            ),
        )
    }

    private fun onAuth(state: Challenged, proof: String): Step {
        // Read again: the headset may have been forgotten since `hello`.
        if (state.hello.mode == "resume") {
            val stored = secretOf(state.hello.deviceId)
            if (stored == null || !Crypto.constantTimeEqual(stored, state.ikm)) return refuse("unknown-device")
        }
        val offer = state.offer ?: return verify(state, proof)
        // One step from the check to `use`, so parallel connections cannot get extra tries or pair
        // twice with one offer.
        return synchronized(offers) {
            when {
                offers.current() !== offer -> refuse("pairing-closed")
                state.hello.mode == "pair-code" && offers.codeLocked() -> refuse("code-locked")
                else -> verify(state, proof)
            }
        }
    }

    private fun verify(state: Challenged, proof: String): Step {
        val hello = state.hello
        val headsetNonce = Crypto.fromBase64url(hello.nonce, Contract.NONCE_BYTES) ?: return refuse("bad-message")
        val transcript = Crypto.transcript(
            hello.protocolMin, hello.protocolMax, state.version, hello.mode, hello.deviceId, me.deviceId,
            headsetNonce, state.pcNonce, state.offer?.codeSalt,
        )
        val proofKey = Crypto.deriveProofKey(state.ikm, headsetNonce, state.pcNonce)
        if (!Crypto.verifyProof(proofKey, "headset", transcript, proof)) {
            val attemptsLeft = if (hello.mode == "pair-code") offers.wrongCode() else null
            return refuse("bad-proof", WRONG_PROOF_DELAY_MS) { it.copy(attemptsLeft = attemptsLeft) }
        }
        // The offer may have expired between the check and here.
        if (state.offer != null && offers.use() == null) return refuse("pairing-closed")

        val secret = if (state.offer == null) {
            state.ikm
        } else {
            Crypto.deriveDeviceSecret(state.ikm, headsetNonce, state.pcNonce)
        }
        val welcome = Welcome(
            proof = Crypto.makeProof(proofKey, "pc", transcript),
            addresses = addresses().take(Contract.MAX_PC_ADDRESSES),
            port = port(),
            appVersion = me.appVersion,
        )
        return Step.Accept(welcome, Peer(hello.mode, hello.deviceId, hello.deviceName, secret))
    }
}
