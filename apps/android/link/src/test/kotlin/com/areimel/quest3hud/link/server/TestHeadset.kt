package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.pair.Crypto
import io.ktor.client.HttpClient
import io.ktor.client.plugins.websocket.DefaultClientWebSocketSession
import io.ktor.client.plugins.websocket.WebSockets
import io.ktor.client.plugins.websocket.webSocketSession
import io.ktor.websocket.Frame
import io.ktor.websocket.readText
import kotlinx.coroutines.withTimeout
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import io.ktor.client.engine.cio.CIO as ClientCIO

internal val JsonObject.type: String get() = text("type")

/** One WebSocket, speaking JSON written by hand so that it does not lean on the server's codec. */
internal suspend fun Speaker.send(json: JsonObject) = send(json.toString())

internal interface Speaker {
    suspend fun send(text: String)

    /** The next message of one of the given types, skipping others. */
    suspend fun expect(vararg types: String): JsonObject
}

internal class TestLink(private val client: HttpClient, private val socket: DefaultClientWebSocketSession) : Speaker {
    override suspend fun send(text: String) = socket.send(Frame.Text(text))

    suspend fun sendBinary() = socket.send(Frame.Binary(true, ByteArray(3)))

    override suspend fun expect(vararg types: String): JsonObject = withTimeout(10_000) {
        var message: JsonObject
        do {
            message = parseJson((socket.incoming.receive() as Frame.Text).readText()) as JsonObject
        } while (message.type !in types)
        message
    }

    /** Reads to the end and returns the close code; null if the socket was just dropped. */
    suspend fun closeCode(): Int? = withTimeout(10_000) {
        while (socket.incoming.receiveCatching().isSuccess) Unit
        socket.closeReason.await()?.code?.toInt()
    }

    suspend fun close() {
        socket.outgoing.send(Frame.Close())
        client.close()
    }
}

internal suspend fun openLink(port: Int): TestLink {
    val client = HttpClient(ClientCIO) { install(WebSockets) }
    return TestLink(client, client.webSocketSession("ws://127.0.0.1:$port/link"))
}

/** The headset's half of protocol section 4. */
internal class TestHeadset(val deviceId: String = "hs_0123456789abcdef") {
    var secret: ByteArray? = null

    class Result(val link: TestLink, val reply: JsonObject) {
        val welcomed: Boolean get() = reply.type == "welcome"
        val errorCode: String? get() = reply.textOrNull("code")
    }

    suspend fun pairByCode(port: Int, code: String = CODE) = connect(port, "pair-code") { salt ->
        Crypto.deriveCodeKey(code, checkNotNull(salt))
    }

    suspend fun pairBySecret(port: Int, pairingSecret: ByteArray) = connect(port, "pair-qr") { pairingSecret }

    suspend fun resume(port: Int) = connect(port, "resume") { checkNotNull(secret) }

    /** Pairs over a socket that answers nothing by itself, not even a close. */
    suspend fun pairByCodeRaw(port: Int, code: String = CODE): RawLink = RawLink(port).also { link ->
        val reply = handshake(link, "pair-code") { salt -> Crypto.deriveCodeKey(code, checkNotNull(salt)) }
        check(reply.type == "welcome")
    }

    /** Resumes over such a socket, from an address of its own. */
    suspend fun resumeRaw(port: Int, from: String): RawLink = RawLink(port, from).also { link ->
        check(handshake(link, "resume") { checkNotNull(secret) }.type == "welcome")
    }

    private suspend fun connect(port: Int, mode: String, ikmOf: (salt: ByteArray?) -> ByteArray): Result {
        val link = openLink(port)
        return Result(link, handshake(link, mode, ikmOf))
    }

    private suspend fun handshake(link: Speaker, mode: String, ikmOf: (salt: ByteArray?) -> ByteArray): JsonObject {
        val nonce = Crypto.randomNonce()
        link.send(
            buildJsonObject {
                put("type", "hello")
                put("protocolMin", 1)
                put("protocolMax", 1)
                put("mode", mode)
                put("deviceId", deviceId)
                put("deviceName", "Test headset")
                put("appVersion", "test")
                put("nonce", Crypto.toBase64url(nonce))
            },
        )
        val challenge = link.expect("challenge", "error")
        if (challenge.type != "challenge") return challenge
        val serverNonce = checkNotNull(Crypto.fromBase64url(challenge.text("nonce"), 32))
        val salt = challenge.textOrNull("codeSalt")?.let { Crypto.fromBase64url(it, 16) }
        val ikm = ikmOf(salt)
        val transcript = Crypto.transcript(
            1, 1, challenge.whole("protocol").toInt(), mode, deviceId, challenge.text("pcId"), nonce, serverNonce, salt,
        )
        val proofKey = Crypto.deriveProofKey(ikm, nonce, serverNonce)
        link.send(
            buildJsonObject {
                put("type", "auth")
                put("proof", Crypto.makeProof(proofKey, "headset", transcript))
            },
        )
        val reply = link.expect("welcome", "error")
        if (reply.type == "welcome" && mode != "resume") {
            secret = Crypto.deriveDeviceSecret(ikm, nonce, serverNonce)
        }
        return reply
    }
}
