package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.wire.WireDoc
import java.security.SecureRandom

/** Document ids (protocol 5.1), the order of documents in a batch (7.3, 7.4) and device ids. */
object Ids {
    data class DocId(val kind: String, val key: String?)

    private val documentId = Regex(Contract.DOCUMENT_ID_PATTERN)
    private val deviceId = Regex(Contract.DEVICE_ID_PATTERN)
    private val safeId = Regex(Contract.ProfileLimits.ID_PATTERN)

    /** All six kinds of the protocol. */
    fun parse(id: String): DocId? {
        if (!documentId.matches(id)) return null
        val slash = id.indexOf('/')
        return if (slash < 0) DocId(id, null) else DocId(id.substring(0, slash), id.substring(slash + 1))
    }

    /** Whether a string may be a profile, note list or scan id. */
    internal fun isSafe(id: String): Boolean = safeId.matches(id)

    fun isDevice(id: String, prefix: String? = null): Boolean =
        deviceId.matches(id) && (prefix == null || id.startsWith("${prefix}_"))

    /** `ph_` and 16 hex digits. */
    fun newDeviceId(): String {
        val bytes = ByteArray(8).also { SecureRandom().nextBytes(it) }
        return "ph_" + bytes.joinToString("") { "%02x".format(java.util.Locale.ROOT, it.toInt() and 0xFF) }
    }

    private fun rank(id: String): Int =
        parse(id)?.let { Contract.documentKinds.indexOf(it.kind) } ?: Contract.documentKinds.size

    /** Live documents before tombstones; within each by kind, then id. */
    val sendOrder: Comparator<WireDoc> =
        compareBy<WireDoc> { it.deleted }.thenBy { rank(it.id) }.thenBy { it.id }

    /** By kind, upserts before tombstones within a kind, then id. */
    val applyOrder: Comparator<WireDoc> =
        compareBy<WireDoc> { rank(it.id) }.thenBy { it.deleted }.thenBy { it.id }
}
