package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.wire.Auth
import com.areimel.quest3hud.link.wire.Challenge
import com.areimel.quest3hud.link.wire.Hello
import com.areimel.quest3hud.link.wire.LinkError
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

private const val PHONE = "ph_8899aabbccddeeff"
private const val HEADSET = "hs_0011223344556677"

class HandshakeTest {
    private var time = 0L
    private val offers = OfferBook({ time })
    private val secrets = HashMap<String, ByteArray>()

    private fun handshake(id: String = PHONE, nonce: () -> ByteArray = Crypto::randomNonce) = Handshake(
        PhoneIdentity(id, { "Pixel 9" }, "0.1.0"), offers, { secrets[it] }, { listOf("192.168.43.1") }, { 47800 }, nonce,
    )

    /** A headset that knows one secret: the offer's, the typed code or the stored one. */
    private inner class Headset(val mode: String, val versions: IntRange = 1..1) {
        private val nonce = Crypto.randomNonce()
        val hello = Hello(versions.first, versions.last, mode, HEADSET, "Quest 3", "0.1.0", Crypto.toBase64url(nonce))
        private var proofKey = ByteArray(0)
        private var transcript = ByteArray(0)
        private var ikm = ByteArray(0)
        private var pcNonce = ByteArray(0)

        fun auth(challenge: Challenge, secret: ByteArray? = null, code: String? = null): Auth {
            pcNonce = Crypto.fromBase64url(challenge.nonce, Contract.NONCE_BYTES)!!
            val salt = challenge.codeSalt?.let { Crypto.fromBase64url(it, Contract.CODE_SALT_BYTES)!! }
            ikm = secret ?: Crypto.deriveCodeKey(code!!, salt!!)
            transcript = Crypto.transcript(
                versions.first, versions.last, challenge.protocol, mode, HEADSET, challenge.pcId, nonce, pcNonce, salt,
            )
            proofKey = Crypto.deriveProofKey(ikm, nonce, pcNonce)
            return Auth(Crypto.makeProof(proofKey, "headset", transcript))
        }

        fun check(accept: Step.Accept) {
            assertTrue(Crypto.verifyProof(proofKey, "pc", transcript, accept.send.proof))
            assertEquals(mode, accept.peer.mode)
            assertEquals(HEADSET, accept.peer.deviceId)
            assertEquals("Quest 3", accept.peer.deviceName)
            val secret = if (mode == "resume") ikm else Crypto.deriveDeviceSecret(ikm, nonce, pcNonce)
            assertArrayEquals(secret, accept.peer.deviceSecret)
        }
    }

    private fun Handshake.challenge(headset: Headset) = (receive(headset.hello) as Step.Continue).send as Challenge

    private fun refused(step: Step): LinkError = (step as Step.Refuse).send

    /** One whole attempt with a typed code. */
    private fun typed(code: String): Step {
        val phone = handshake()
        val headset = Headset("pair-code")
        return when (val first = phone.receive(headset.hello)) {
            is Step.Continue -> phone.receive(headset.auth(first.send as Challenge, code = code))
            else -> first
        }
    }

    private fun wrong(code: String) = (if (code.startsWith("0")) "1" else "0") + code.drop(1)

    @Test
    fun pairByQrCode() {
        val offer = offers.create()
        val phone = handshake()
        val headset = Headset("pair-qr", 1..3)
        assertEquals(Contract.HANDSHAKE_STEP_TIMEOUT_MS, phone.timeoutMs)
        val challenge = phone.challenge(headset)
        assertNull(challenge.codeSalt)
        assertEquals(1, challenge.protocol)
        assertEquals(PHONE, challenge.pcId)
        assertEquals(Contract.AUTH_TIMEOUT_MS, phone.timeoutMs)
        val accept = phone.receive(headset.auth(challenge, secret = offer.secret)) as Step.Accept
        headset.check(accept)
        assertEquals(listOf("192.168.43.1"), accept.send.addresses)
        assertEquals(47800, accept.send.port)
        assertNull(offers.current())
    }

    @Test
    fun pairByTypedCodeThenResume() {
        val offer = offers.create()
        val phone = handshake()
        val headset = Headset("pair-code")
        val accept = phone.receive(headset.auth(phone.challenge(headset), code = offer.code)) as Step.Accept
        headset.check(accept)

        secrets[HEADSET] = accept.peer.deviceSecret
        val again = handshake()
        val returning = Headset("resume")
        val challenge = again.challenge(returning)
        assertNull(challenge.codeSalt)
        returning.check(again.receive(returning.auth(challenge, secret = accept.peer.deviceSecret)) as Step.Accept)
    }

    /** The resume vectors, whose secret and nonces can all be given to the phone. */
    @Test
    fun resumeVectors() {
        for (case in Vectors.cases("handshakes").filter { it.obj("input").text("mode") == "resume" }) {
            val input = case.obj("input")
            val expected = case.obj("expected")
            secrets[input.text("deviceId")] = Vectors.bytes(input, "deviceSecret")
            val phone = handshake(input.text("pcId")) { Vectors.bytes(input, "pcNonce") }
            val nonce = input.obj("headsetNonce").text("base64url")
            phone.receive(
                Hello(
                    input.whole("protocolMin").toInt(), input.whole("protocolMax").toInt(), "resume",
                    input.text("deviceId"), "Quest 3", "0.1.0", nonce,
                ),
            )
            val accept = phone.receive(Auth(expected.text("headsetProof"))) as Step.Accept
            assertEquals(expected.text("pcProof"), accept.send.proof)
        }
    }

    @Test
    fun threeWrongCodesLock() {
        val offer = offers.create()
        for (left in 2 downTo 0) {
            val step = typed(wrong(offer.code)) as Step.Refuse
            assertEquals("bad-proof", step.send.code)
            assertEquals(left, step.send.attemptsLeft)
            assertEquals(1000L, step.delayMs)
            assertEquals(Contract.Close.AUTH_FAILED, step.closeCode)
        }
        assertEquals("code-locked", refused(typed(offer.code)).code)
        // The QR way stays open.
        val phone = handshake()
        val headset = Headset("pair-qr")
        headset.check(phone.receive(headset.auth(phone.challenge(headset), secret = offer.secret)) as Step.Accept)
    }

    @Test
    fun connectionsOpenBeforeTheLockGetNoExtraTry() {
        val offer = offers.create()
        val open = List(4) { handshake() to Headset("pair-code") }
        val auths = open.map { (phone, headset) -> headset.auth(phone.challenge(headset), code = wrong(offer.code)) }
        val codes = open.zip(auths).map { (link, auth) -> refused(link.first.receive(auth)).code }
        assertEquals(listOf("bad-proof", "bad-proof", "bad-proof", "code-locked"), codes)
    }

    @Test
    fun aWrongQrProofCountsNoCodeTry() {
        offers.create()
        val phone = handshake()
        val headset = Headset("pair-qr")
        val error = refused(phone.receive(headset.auth(phone.challenge(headset), secret = ByteArray(16))))
        assertEquals("bad-proof", error.code)
        assertNull(error.attemptsLeft)
    }

    @Test
    fun oneOfferPairsOnce() {
        val offer = offers.create()
        val open = List(2) { handshake() to Headset("pair-qr") }
        val auths = open.map { (phone, headset) -> headset.auth(phone.challenge(headset), secret = offer.secret) }
        assertTrue(open[0].first.receive(auths[0]) is Step.Accept)
        assertEquals("pairing-closed", refused(open[1].first.receive(auths[1])).code)
    }

    @Test
    fun closedExpiredCancelledAndReplacedOffers() {
        assertEquals("pairing-closed", refused(handshake().receive(Headset("pair-qr").hello)).code)

        for (end in listOf({ time += Contract.OFFER_LIFETIME_MS }, offers::cancel, { offers.create(); Unit })) {
            val offer = offers.create()
            val phone = handshake()
            val headset = Headset("pair-qr")
            val auth = headset.auth(phone.challenge(headset), secret = offer.secret)
            end()
            assertEquals("pairing-closed", refused(phone.receive(auth)).code)
        }
    }

    @Test
    fun unknownAndForgottenDevice() {
        assertEquals("unknown-device", refused(handshake().receive(Headset("resume").hello)).code)

        val secret = ByteArray(32) { 7 }
        secrets[HEADSET] = secret
        val phone = handshake()
        val headset = Headset("resume")
        val auth = headset.auth(phone.challenge(headset), secret = secret)
        secrets.clear()
        assertEquals("unknown-device", refused(phone.receive(auth)).code)
    }

    @Test
    fun versionMismatch() {
        val step = handshake().receive(Headset("resume", 2..3).hello) as Step.Refuse
        assertEquals("version-unsupported", step.send.code)
        assertEquals(1, step.send.protocolMin)
        assertEquals(1, step.send.protocolMax)
        assertEquals(Contract.Close.VERSION_UNSUPPORTED, step.closeCode)
        assertEquals("bad-message", refused(handshake().receive(Headset("resume", 2..1).hello)).code)
    }

    @Test
    fun outOfOrderAndAfterTheEnd() {
        offers.create()
        assertEquals("bad-message", refused(handshake().receive(Auth("x"))).code)
        val twice = handshake()
        val headset = Headset("pair-qr")
        twice.receive(headset.hello)
        assertEquals("bad-message", refused(twice.receive(headset.hello)).code)
        val late = handshake()
        assertEquals("timeout", refused(late.timedOut()).code)
        assertEquals("bad-message", refused(late.receive(headset.hello)).code)
    }

    @Test
    fun errorsNameThePhone() {
        for (code in Contract.errorCodes) {
            val (error, closeCode) = linkError(code)
            assertEquals(Contract.errorCloseCodes[code], closeCode)
            assertTrue(error.message, "PC" !in error.message)
        }
    }

    // ---- the text path, through LinkCodec

    private fun helloText(padding: Int = 0) = buildJsonObject {
        val hello = Headset("pair-qr").hello
        put("type", "hello")
        put("protocolMin", hello.protocolMin)
        put("protocolMax", hello.protocolMax)
        put("mode", hello.mode)
        put("deviceId", hello.deviceId)
        put("deviceName", hello.deviceName)
        put("appVersion", hello.appVersion)
        put("nonce", hello.nonce)
        if (padding > 0) put("extra", "x".repeat(padding))
    }.toString()

    @Test
    fun readsTextAndRefusesBadOrOversized() {
        offers.create()
        assertTrue(handshake().receive(helloText()) is Step.Continue)
        val big = handshake().receive(helloText(Contract.MAX_MESSAGE_BYTES_BEFORE_AUTH)) as Step.Refuse
        assertEquals("too-large", big.send.code)
        assertEquals(Contract.Close.TOO_LARGE, big.closeCode)
        assertEquals("bad-message", refused(handshake().receive("not json")).code)
        assertEquals("bad-message", refused(handshake().receive("{\"type\":\"nonsense\"}")).code)
    }
}
