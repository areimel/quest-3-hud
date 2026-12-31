// The QR payload of protocol 3.2 and 12, as packages/schema/src/link/pairUri.ts.
// Errors never contain the secret.
package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.Ids
import java.nio.ByteBuffer
import java.nio.charset.CharacterCodingException

sealed interface PairUriResult {
    /** `kind` is `pc` or `phone`; `name` is empty when unknown. */
    class Ok(
        val addresses: List<String>, val port: Int, val deviceId: String, val name: String,
        val secret: ByteArray, val kind: String,
    ) : PairUriResult

    /** `not-pairing`, `version-unsupported` or `invalid`. */
    data class Failed(val reason: String) : PairUriResult
}

object PairUri {
    private val URI = Regex("([a-zA-Z][a-zA-Z0-9+.-]*)://([^/?#]*)(.*)", RegexOption.DOT_MATCHES_ALL)
    private val PORT = Regex("[0-9]{1,5}")
    /** Left as they are by JavaScript's `encodeURIComponent`, beside ASCII letters and digits. */
    private const val UNRESERVED = "-_.!~*'()"

    /** The phone's offer. The name is shortened by whole code points until the payload fits. */
    fun build(addresses: List<String>, port: Int, deviceId: String, name: String, secret: ByteArray): String {
        require(
            areOfferFieldsValid(addresses, port, deviceId, "ph") && secret.size == Contract.PAIRING_SECRET_BYTES,
        ) { "invalid pairing offer" }
        val head = "${Contract.PAIR_URI_SCHEME}://pair?v=1&a=${addresses.joinToString(",")}&p=$port&i=$deviceId&k=phone"
        val tail = "&s=${Crypto.toBase64url(secret)}"
        // A lone surrogate cannot be percent-encoded, so it is dropped.
        val encoded = codePoints(name).filterNot { it in 0xd800..0xdfff }.map(::encode)
        val room = Contract.PAIR_URI_MAX_LENGTH - head.length - tail.length - "&n=".length
        var length = 0
        val fitting = encoded.takeWhile { part ->
            length += part.length
            length <= room
        }.joinToString("")
        return head + (if (fitting.isEmpty()) "" else "&n=$fitting") + tail
    }

    fun parse(uri: String): PairUriResult {
        val match = URI.matchEntire(uri)
        val (scheme, host, rest) = match?.destructured ?: return PairUriResult.Failed("not-pairing")
        if (scheme.lowercase() != Contract.PAIR_URI_SCHEME || host.lowercase() != "pair") {
            return PairUriResult.Failed("not-pairing")
        }
        val invalid = PairUriResult.Failed("invalid")
        if (!rest.startsWith("?") || '#' in rest) return invalid
        val params = readParams(rest.drop(1)) ?: return invalid
        val version = params["v"] ?: return invalid
        if (version != "1") return PairUriResult.Failed("version-unsupported")

        val addresses = params["a"].orEmpty().split(",")
        val port = params["p"]?.takeIf(PORT::matches)?.toInt() ?: 0
        val deviceId = params["i"].orEmpty()
        // A PC's offer has no `k`; writing it, even as `k=pc`, is not allowed.
        val kind = when (params["k"]) {
            null -> "pc"
            "phone" -> "phone"
            else -> return invalid
        }
        val prefix = if (kind == "phone") "ph" else "pc"
        if (!areOfferFieldsValid(addresses, port, deviceId, prefix)) return invalid
        val name = decode(params["n"].orEmpty()) ?: return invalid
        val secret = Crypto.fromBase64url(params["s"].orEmpty(), Contract.PAIRING_SECRET_BYTES) ?: return invalid
        return PairUriResult.Ok(addresses, port, deviceId, name, secret, kind)
    }

    private fun areOfferFieldsValid(addresses: List<String>, port: Int, deviceId: String, prefix: String) =
        addresses.size in 1..Contract.MAX_PC_ADDRESSES_IN_QR &&
            addresses.all(LocalNetwork::isLocalIpv4Literal) &&
            port in 1..65535 &&
            Ids.isDevice(deviceId, prefix)

    /** Null when a parameter is repeated. */
    private fun readParams(query: String): Map<String, String>? {
        val params = HashMap<String, String>()
        for (pair in query.split("&")) {
            if (pair.isEmpty()) continue
            val key = pair.substringBefore('=')
            if (params.put(key, pair.substringAfter('=', "")) != null) return null
        }
        return params
    }

    private fun codePoints(text: String): List<Int> {
        val points = mutableListOf<Int>()
        var index = 0
        while (index < text.length) {
            val point = text.codePointAt(index)
            points.add(point)
            index += Character.charCount(point)
        }
        return points
    }

    private fun encode(point: Int): String {
        val text = String(Character.toChars(point))
        val plain = point < 128 && (text[0].isLetterOrDigit() || text[0] in UNRESERVED)
        if (plain) return text
        return text.toByteArray(Charsets.UTF_8).joinToString("") { "%%%02X".format(it.toInt() and 0xff) }
    }

    /** As `decodeURIComponent`: `+` stays, and a broken escape or broken UTF-8 gives null. */
    private fun decode(encoded: String): String? {
        val result = StringBuilder()
        var index = 0
        while (index < encoded.length) {
            if (encoded[index] != '%') {
                result.append(encoded[index++])
                continue
            }
            val bytes = mutableListOf<Byte>()
            while (index < encoded.length && encoded[index] == '%') {
                val high = hexDigit(encoded.getOrNull(index + 1)) ?: return null
                val low = hexDigit(encoded.getOrNull(index + 2)) ?: return null
                bytes.add((high * 16 + low).toByte())
                index += 3
            }
            try {
                // A fresh decoder reports broken input instead of replacing it.
                result.append(Charsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes.toByteArray())))
            } catch (e: CharacterCodingException) {
                return null
            }
        }
        return result.toString()
    }

    private fun hexDigit(char: Char?): Int? = when (char) {
        in '0'..'9' -> char!! - '0'
        in 'a'..'f' -> char!! - 'a' + 10
        in 'A'..'F' -> char!! - 'A' + 10
        else -> null
    }
}
