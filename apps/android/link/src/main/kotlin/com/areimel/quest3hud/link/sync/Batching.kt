// Splitting documents into `sync.docs` messages within the protocol's limits (7.3).
package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject

/** Room for `{"type":"sync.docs","seq":...,"docs":[]}` around the entries. */
private const val ENVELOPE_BYTES = 128

internal fun utf8Bytes(text: String): Int = text.toByteArray(Charsets.UTF_8).size

/** Bytes of one entry in a message, its comma included. */
private fun entryBytes(doc: WireDoc): Int = 1 + utf8Bytes(
    buildJsonObject {
        put("id", doc.id)
        putJsonObject("rev") {
            put("t", doc.rev.t)
            put("d", doc.rev.d)
        }
        if (doc.deleted) put("deleted", true) else doc.body?.let { put("body", it) }
    }.toString(),
)

/**
 * Fills messages in order. Each group stays in one message, unless it alone is over the document
 * count or the hard size limit. No message names a document twice, ignoring case.
 */
internal fun toBatches(groups: List<List<WireDoc>>): List<List<WireDoc>> {
    val batches = mutableListOf<List<WireDoc>>()
    var batch = mutableListOf<WireDoc>()
    val ids = mutableSetOf<String>()
    var bytes = ENVELOPE_BYTES

    fun close() {
        if (batch.isNotEmpty()) batches.add(batch)
        batch = mutableListOf()
        ids.clear()
        bytes = ENVELOPE_BYTES
    }

    fun add(entries: List<WireDoc>, size: Int) {
        val fits = batch.size + entries.size <= Contract.MAX_DOCUMENTS_PER_MESSAGE &&
            bytes + size <= Contract.BATCH_TARGET_BYTES &&
            entries.none { it.id.lowercase() in ids }
        if (!fits) close()
        batch.addAll(entries)
        entries.forEach { ids.add(it.id.lowercase()) }
        bytes += size
    }

    for (group in groups) {
        val sizes = group.map(::entryBytes)
        val size = sizes.sum()
        val whole = group.size <= Contract.MAX_DOCUMENTS_PER_MESSAGE &&
            ENVELOPE_BYTES + size <= Contract.MAX_MESSAGE_BYTES &&
            group.distinctBy { it.id.lowercase() }.size == group.size
        if (whole) add(group, size) else group.forEachIndexed { i, doc -> add(listOf(doc), sizes[i]) }
    }
    close()
    return batches
}
