package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.pair.Vectors.hex
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class CryptoTest {
    private class Computed(val ikm: ByteArray, val transcript: ByteArray, val proofKey: ByteArray, val secret: ByteArray)

    /** `changes` replaces values of the input, as the `mustFail` cases do. */
    private fun compute(input: JsonObject): Computed {
        val mode = input.text("mode")
        val headsetNonce = Vectors.bytes(input, "headsetNonce")
        val pcNonce = input.textOrNull("pcNonceHex")?.let(::hex) ?: Vectors.bytes(input, "pcNonce")
        val salt = if (input["codeSalt"] != null) Vectors.bytes(input, "codeSalt") else null
        val ikm = when {
            input["pairingSecret"] != null -> Vectors.bytes(input, "pairingSecret")
            input["code"] != null -> Crypto.deriveCodeKey(input.text("code"), salt!!)
            else -> Vectors.bytes(input, "deviceSecret")
        }
        val transcript = Crypto.transcript(
            input.whole("protocolMin").toInt(), input.whole("protocolMax").toInt(), input.whole("protocol").toInt(),
            mode, input.text("deviceId"), input.text("pcId"), headsetNonce, pcNonce, salt,
        )
        val secret = if (input["deviceSecret"] != null) ikm else Crypto.deriveDeviceSecret(ikm, headsetNonce, pcNonce)
        return Computed(ikm, transcript, Crypto.deriveProofKey(ikm, headsetNonce, pcNonce), secret)
    }

    @Test
    fun knownAnswers() {
        for (case in Vectors.cases("knownAnswers")) {
            val ikm = hex(case.text("ikmHex"))
            val salt = hex(case.text("saltHex"))
            assertEquals(case.text("prkHex"), hex(Crypto.hmacSha256(salt, ikm)))
            assertEquals(case.text("okm32Hex"), hex(Crypto.deriveKey(ikm, salt, hex(case.text("infoHex")))))
        }
    }

    @Test
    fun everyHandshake() {
        for (case in Vectors.cases("handshakes")) {
            val name = case.text("name")
            val expected = case.obj("expected")
            val got = compute(case.obj("input"))
            assertEquals(name, expected.text("ikmHex"), hex(got.ikm))
            assertEquals(name, expected.text("transcriptHex"), hex(got.transcript))
            assertEquals(name, expected.text("proofKeyHex"), hex(got.proofKey))
            assertEquals(name, expected.text("headsetProof"), Crypto.makeProof(got.proofKey, "headset", got.transcript))
            assertEquals(name, expected.text("pcProof"), Crypto.makeProof(got.proofKey, "pc", got.transcript))
            assertEquals(name, expected.text("deviceSecretHex"), hex(got.secret))
            assertTrue(name, Crypto.verifyProof(got.proofKey, "headset", got.transcript, expected.text("headsetProof")))
        }
    }

    @Test
    fun mustFail() {
        val handshakes = Vectors.cases("handshakes").associateBy { it.text("name") }
        for (case in Vectors.cases("mustFail")) {
            val used = handshakes.getValue(case.text("useCase"))
            val expected = used.obj("expected")
            val changes = case["verifierChanges"] as? JsonObject
            val got = compute(JsonObject(used.obj("input") + changes.orEmpty()))
            val presented = expected.text(case.textOrNull("presentAsHeadsetProof") ?: "headsetProof")
            assertFalse(case.text("name"), Crypto.verifyProof(got.proofKey, "headset", got.transcript, presented))
        }
    }

    @Test
    fun base64urlTakesOnlyTheStatedLengthAndAlphabet() {
        val bytes = ByteArray(16) { it.toByte() }
        val text = Crypto.toBase64url(bytes)
        assertEquals("AAECAwQFBgcICQoLDA0ODw", text)
        assertArrayEquals(bytes, Crypto.fromBase64url(text, 16))
        assertNotNull(Crypto.fromBase64url("_-7dzLuqmYh3ZlVEMyIRAA", 16))
        for (bad in listOf("", "$text=", "$text==", text.dropLast(1), "+/" + text.drop(2), " " + text.drop(1))) {
            assertNull(bad, Crypto.fromBase64url(bad, 16))
        }
    }
}
