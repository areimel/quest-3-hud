// What the store requires of a document, for local edits and received ones alike
// (port of `packages/core/src/store/documentRules.ts`). Call inside a transaction.
package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.docs.Shipped
import com.areimel.quest3hud.link.docs.Text

internal fun DocStore.liveRows(kind: String): List<DocRow> =
    readAll().filter { it.body != null && it.id.substringBefore('/') == kind }.sortedBy { it.id }

/**
 * Protocol 5.1: a profile id may not differ from a shipped or stored one only in case. A tombstone
 * counts as stored for an id with no row of its own.
 */
internal fun DocStore.clashesInCase(id: String): Boolean {
    if (!id.startsWith("profile/")) return false
    fun differsInCase(other: String) = other != id && Text.sameIgnoringCase(other, id)
    val live = Contract.shippedProfileIds.map { "profile/$it" } + liveRows("profile").map { it.id }
    if (live.any(::differsInCase)) return true
    return read(id) == null && readAll().any { differsInCase(it.id) }
}

internal fun isShippedProfileDoc(id: String): Boolean {
    val doc = Ids.parse(id) ?: return false
    return doc.kind == "profile" && doc.key != null && Shipped.isShipped(doc.key)
}

internal fun DocStore.isLastNoteList(id: String): Boolean = liveRows("notes").singleOrNull()?.id == id
