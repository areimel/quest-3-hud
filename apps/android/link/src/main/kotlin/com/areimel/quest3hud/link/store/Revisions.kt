// Revisions, manifests and tombstones (protocol 6 and 7): a port of `packages/schema/src/link/revisions.ts`.
// Pure functions only.
package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.wire.WireDoc

/** When (link time, ms) and by which device a document last changed. */
data class Revision(val t: Long, val d: String)

data class ManifestEntry(val rev: Revision, val deleted: Boolean)

/** `INVALID` means the document must be rejected (7.5). */
enum class Decision { APPLY, IGNORE, INVALID }

/** Which ids to send to the peer and which to expect from it, both in protocol order. */
data class SyncPlan(val send: List<String>, val expect: List<String>)

/** Content this phone has not touched (6.3). Never sent, and anything from the headset beats it. */
val PLACEHOLDER_REVISION = Revision(0, "")

private val SINGLETON_IDS = setOf("timer", "weather", "prefs")

/** By t, then by d, which `compareTo` orders by UTF-16 unit (6.1). */
fun compareRevisions(a: Revision, b: Revision): Int = if (a.t != b.t) a.t.compareTo(b.t) else a.d.compareTo(b.d)

/** Revision for a new edit (6.2). `previous` is the stored one, a tombstone's included. */
fun nextRevision(now: Long, device: String, previous: Revision? = null): Revision {
    val t = if (previous == null) now else maxOf(now, previous.t + 1)
    return Revision(minOf(t, Contract.MAX_REVISION_MS), device)
}

/** True when a side holding `held` refuses `incoming` (6.5). */
fun isTooFarAhead(incoming: Revision, held: Revision?, linkNow: Long): Boolean =
    incoming.t > maxOf(linkNow, held?.t ?: 0) + Contract.MAX_FUTURE_SKEW_MS

/** The revision to store in place of `mine` when the peer, holding `theirs`, would refuse it; null when it can stay. */
fun repaired(mine: Revision, theirs: Revision?, linkNow: Long, device: String): Revision? =
    if (isTooFarAhead(mine, theirs, linkNow)) nextRevision(linkNow, device, theirs) else null

/** `timer`, `weather` and `prefs` cannot be deleted (6.4). */
fun isDeletableId(id: String): Boolean = id !in SINGLETON_IDS

/** Whether a peer that lists `docKinds` holds this id (12.2). Null means every kind. */
fun isServed(id: String, docKinds: Collection<String>?): Boolean =
    docKinds == null || id.substringBefore('/') in docKinds

/** What to do with an incoming document (7.4 step 2 and 6.4). Without `now` the future check is left out. */
fun classify(local: ManifestEntry?, id: String, incoming: ManifestEntry, now: Long? = null): Decision {
    val rev = incoming.rev
    return when {
        Ids.parse(id) == null -> Decision.INVALID
        incoming.deleted && !isDeletableId(id) -> Decision.INVALID
        rev.t < 0 || rev.t > Contract.MAX_REVISION_MS || !Ids.isDevice(rev.d) -> Decision.INVALID
        now != null && isTooFarAhead(rev, local?.rev, now) -> Decision.INVALID
        local == null || compareRevisions(rev, local.rev) > 0 -> Decision.APPLY
        else -> Decision.IGNORE
    }
}

/** True when a tombstone of time `t` is older than 90 days (kept at exactly 90). */
fun isTombstoneExpired(t: Long, now: Long): Boolean = now - t > Contract.TOMBSTONE_LIFETIME_MS

/** Tombstones to forget: expired ones, then the oldest beyond the limit (6.4). Never a live entry. */
fun tombstonesToDrop(manifest: Map<String, ManifestEntry>, now: Long): List<String> {
    val (expired, kept) = manifest.entries.filter { it.value.deleted }
        .partition { isTombstoneExpired(it.value.rev.t, now) }
    val oldestFirst = kept.sortedWith { a, b ->
        compareRevisions(a.value.rev, b.value.rev).takeIf { it != 0 } ?: a.key.compareTo(b.key)
    }
    val excess = maxOf(0, oldestFirst.size - Contract.MAX_TOMBSTONES)
    return (expired + oldestFirst.take(excess)).map { it.key }
}

/** 7.1: each side sends what the peer lacks or holds older. `remote` is the wire form, with no tombstone flags. */
fun diffManifests(local: Map<String, ManifestEntry>, remote: Map<String, Revision>): SyncPlan {
    fun newer(rev: Revision, than: Revision?) = than == null || compareRevisions(rev, than) > 0
    val send = local.filter { (id, mine) -> newer(mine.rev, remote[id]) }
        .map { (id, mine) -> WireDoc(id, mine.rev, null, mine.deleted) }
    val expect = remote.filter { (id, theirs) -> newer(theirs, local[id]?.rev) }
        .map { (id, theirs) -> WireDoc(id, theirs, null, false) }
    return SyncPlan(send.sortedWith(Ids.sendOrder).map { it.id }, expect.sortedWith(Ids.applyOrder).map { it.id })
}
