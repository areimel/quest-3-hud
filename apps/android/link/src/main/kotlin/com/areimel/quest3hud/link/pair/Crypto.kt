// Byte construction, proofs and keys of protocol sections 3 and 4, as packages/schema/src/link/crypto.ts.
// Nothing here may put a secret, code, key, proof or nonce into a log or an error message.
package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import java.io.ByteArrayOutputStream
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import javax.crypto.Mac
import javax.crypto.SecretKeyFactory
import javax.crypto.spec.PBEKeySpec
import javax.crypto.spec.SecretKeySpec

object Crypto {
    private const val HMAC = "HmacSHA256"
    private const val KEY_BYTES = 32
    private val BASE64URL_CHARS = Regex("[A-Za-z0-9_-]*")
    private val random = SecureRandom()

    fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray =
        Mac.getInstance(HMAC).run {
            init(SecretKeySpec(key, HMAC))
            doFinal(data)
        }

    /** HKDF-SHA256 (RFC 5869) with a 32-byte output. */
    fun deriveKey(ikm: ByteArray, salt: ByteArray, info: ByteArray): ByteArray =
        hmacSha256(hmacSha256(salt, ikm), info + 1.toByte())

    private fun deriveKey(ikm: ByteArray, salt: ByteArray, info: String) =
        deriveKey(ikm, salt, info.toByteArray(Charsets.US_ASCII))

    /** Each part as uint16 big-endian byte length, then the bytes. Text is UTF-8, numbers decimal text. */
    fun lengthPrefixed(vararg parts: Any): ByteArray {
        val out = ByteArrayOutputStream()
        for (part in parts) {
            val bytes = part as? ByteArray ?: part.toString().toByteArray(Charsets.UTF_8)
            require(bytes.size <= 0xffff) { "a part of a signed message is too long" }
            out.write(bytes.size shr 8)
            out.write(bytes.size and 0xff)
            out.write(bytes)
        }
        return out.toByteArray()
    }

    fun toBase64url(bytes: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(bytes)

    /** Null unless the text is unpadded base64url of exactly `byteLength` bytes. */
    fun fromBase64url(text: String, byteLength: Int): ByteArray? {
        if (text.length != (byteLength * 4 + 2) / 3 || !BASE64URL_CHARS.matches(text)) return null
        return Base64.getUrlDecoder().decode(text)
    }

    fun constantTimeEqual(a: ByteArray, b: ByteArray): Boolean = MessageDigest.isEqual(a, b)

    /** The ikm of mode pair-code. The code must already be normalised. Blocks. */
    fun deriveCodeKey(code: String, codeSalt: ByteArray): ByteArray {
        requireLength(codeSalt, Contract.CODE_SALT_BYTES, "codeSalt")
        val spec = PBEKeySpec(code.toCharArray(), codeSalt, Contract.CODE_PBKDF2_ITERATIONS, KEY_BYTES * 8)
        return try {
            SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).encoded
        } finally {
            spec.clearPassword()
        }
    }

    /** `codeSalt` is signed only in pair-code and ignored in the other modes. */
    fun transcript(
        protocolMin: Int, protocolMax: Int, protocol: Int, mode: String, deviceId: String, pcId: String,
        headsetNonce: ByteArray, pcNonce: ByteArray, codeSalt: ByteArray?,
    ): ByteArray {
        val salt = if (mode == "pair-code") {
            requireLength(codeSalt ?: ByteArray(0), Contract.CODE_SALT_BYTES, "codeSalt")
        } else {
            ByteArray(0)
        }
        return lengthPrefixed(
            "q3hud-link/1", protocolMin, protocolMax, protocol, mode, deviceId, pcId,
            requireLength(headsetNonce, Contract.NONCE_BYTES, "headsetNonce"),
            requireLength(pcNonce, Contract.NONCE_BYTES, "pcNonce"),
            salt,
        )
    }

    fun deriveProofKey(ikm: ByteArray, headsetNonce: ByteArray, pcNonce: ByteArray): ByteArray =
        deriveKey(ikm, nonceSalt(headsetNonce, pcNonce), "q3hud/1 proof")

    /** Pairing modes only; resume keeps the secret it has. */
    fun deriveDeviceSecret(ikm: ByteArray, headsetNonce: ByteArray, pcNonce: ByteArray): ByteArray =
        deriveKey(ikm, nonceSalt(headsetNonce, pcNonce), "q3hud/1 device-secret")

    /** `role` is `headset` or `pc`; the phone's role is `pc` too. */
    fun makeProof(proofKey: ByteArray, role: String, transcript: ByteArray): String =
        toBase64url(proofBytes(proofKey, role, transcript))

    fun verifyProof(proofKey: ByteArray, role: String, transcript: ByteArray, presented: String): Boolean {
        val bytes = fromBase64url(presented, KEY_BYTES) ?: return false
        return constantTimeEqual(bytes, proofBytes(proofKey, role, transcript))
    }

    fun randomBytes(count: Int): ByteArray = ByteArray(count).also(random::nextBytes)

    fun randomNonce(): ByteArray = randomBytes(Contract.NONCE_BYTES)

    /** Uniform in 0 until `bound`, without modulo bias. */
    fun randomIndex(bound: Int): Int = random.nextInt(bound)

    private fun proofBytes(proofKey: ByteArray, role: String, transcript: ByteArray) =
        hmacSha256(proofKey, lengthPrefixed(role) + transcript)

    private fun nonceSalt(headsetNonce: ByteArray, pcNonce: ByteArray): ByteArray =
        requireLength(headsetNonce, Contract.NONCE_BYTES, "headsetNonce") +
            requireLength(pcNonce, Contract.NONCE_BYTES, "pcNonce")

    private fun requireLength(bytes: ByteArray, expected: Int, what: String): ByteArray {
        require(bytes.size == expected) { "$what must be $expected bytes" }
        return bytes
    }
}
