// Checks shared by the message readers. They follow protocol 9 and packages/schema/src/link/messages.ts.
// A failure throws BadField with a field name only, never the value.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.store.Revision
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

internal object WireChecks {
    private val deviceIdPattern = Regex(Contract.DEVICE_ID_PATTERN)

    /** Unpadded base64url of exactly `bytes` bytes (protocol 1). */
    private fun base64url(bytes: Int): Regex {
        val length = (bytes * 4 + 2) / 3
        return Regex("[A-Za-z0-9_-]{$length}")
    }

    private val nonce = base64url(Contract.NONCE_BYTES)
    private val proof = base64url(Contract.DEVICE_SECRET_BYTES)
    private val codeSalt = base64url(Contract.CODE_SALT_BYTES)
    private val ipv4 = Regex("(25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)(\\.(25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)){3}")

    /** `prefix` is `hs`, `pc` or `ph`; null accepts any of them. */
    fun isDeviceId(id: String, prefix: String? = null): Boolean =
        deviceIdPattern.matches(id) && (prefix == null || id.startsWith("${prefix}_"))

    fun deviceId(json: JsonObject, key: String, prefix: String? = null): String {
        val id = json.text(key)
        if (!isDeviceId(id, prefix)) throw BadField(key, "not a device id")
        return id
    }

    fun nonce(json: JsonObject, key: String): String = matching(json.text(key), nonce, key, "not a nonce")
    fun proof(json: JsonObject, key: String): String = matching(json.text(key), proof, key, "not a proof")
    fun codeSalt(value: String, key: String): String = matching(value, codeSalt, key, "not a code salt")

    fun ipv4Address(value: String, key: String): String = matching(value, ipv4, key, "not an IPv4 address")

    private fun matching(value: String, pattern: Regex, key: String, why: String): String {
        if (!pattern.matches(value)) throw BadField(key, why)
        return value
    }

    /** A name for display: at most 40 characters (protocol 9, hello). */
    fun displayName(json: JsonObject, key: String): String {
        val value = json.text(key)
        if (value.length > Contract.DEVICE_NAME_MAX_LENGTH) throw BadField(key, "longer than 40")
        return value
    }

    /** A whole number of at least `min`, as an Int. */
    fun intAtLeast(json: JsonObject, key: String, min: Int): Int {
        val value = json.whole(key)
        if (value < min || value > Int.MAX_VALUE) throw BadField(key, "out of range")
        return value.toInt()
    }

    fun intAtLeastOrNull(json: JsonObject, key: String, min: Int): Int? =
        if (json.isPresent(key)) intAtLeast(json, key, min) else null

    /** A link time or a sent time: a whole number, not negative. */
    fun timeMs(json: JsonObject, key: String): Long {
        val value = json.whole(key)
        if (value < 0) throw BadField(key, "negative")
        return value
    }

    fun timeMsOrNull(json: JsonObject, key: String): Long? = if (json.isPresent(key)) timeMs(json, key) else null

    /** One of `values`, as text. */
    fun oneOf(json: JsonObject, key: String, values: List<String>): String {
        val value = json.text(key)
        if (value !in values) throw BadField(key, "not a known value")
        return value
    }

    /** A revision: `t` from 0 to the largest allowed time, `d` any device id (protocol 6.1). */
    fun revision(value: JsonElement?, key: String): Revision {
        val json = value as? JsonObject ?: throw BadField(key, "missing or not an object")
        val t = json.whole("t")
        if (t < 0 || t > Contract.MAX_REVISION_MS) throw BadField(key, "time out of range")
        val d = json.text("d")
        if (!isDeviceId(d)) throw BadField(key, "not a device id")
        return Revision(t, d)
    }

    /**
     * The UTF-8 length of [text] as TextEncoder counts it: a lone surrogate is three bytes (U+FFFD), so
     * the phone and the headset agree on the size limit.
     */
    fun utf8Length(text: String): Long {
        var bytes = 0L
        var i = 0
        while (i < text.length) {
            val c = text[i]
            bytes += when {
                c.code < 0x80 -> 1
                c.code < 0x800 -> 2
                c.isHighSurrogate() && i + 1 < text.length && text[i + 1].isLowSurrogate() -> {
                    i++
                    4
                }
                else -> 3
            }
            i++
        }
        return bytes
    }
}

/** Whether a key holds something other than absent or JSON null. */
internal fun JsonObject.isPresent(key: String): Boolean = this[key].let { it != null && it !is JsonNull }

/** The text of a JSON string, or null for any other value. */
internal fun JsonElement.textValue(): String? = (this as? JsonPrimitive)?.takeIf { it.isString }?.content
