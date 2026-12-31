package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class DocumentsSyncTest : DocumentsFixture() {
    @Test
    fun aReceivedRevisionIsStoredAsItCame() {
        val rev = rev(t = now - 1)
        assertEquals(ApplyResult.Applied("notes/a", rev), apply(incoming(list("a"), rev)).single())
        assertEquals(rev, documents.row("notes/a")!!.rev)
        assertEquals(listOf(listOf("notes/a") to false), events)
        assertEquals(ApplyResult.Ignored("notes/a", rev), apply(incoming(list("a"), rev)).single())
    }

    @Test
    fun aListArrivesIsDeletedAndComesBack() {
        apply(incoming(list("keep")), incoming(list("a")))
        apply(tombstone("notes/a", rev(t = now + 1)))
        assertNull(documents.get("notes/a"))
        assertTrue(documents.manifest(null).getValue("notes/a").deleted)
        assertTrue(documents.readForSend(listOf("notes/a")).single().deleted)
        documents.commit(listOf(put(list("a"))))
        assertEquals(Revision(now + 2, phone), documents.row("notes/a")!!.rev)
        assertEquals(list("a"), documents.get("notes/a"))
    }

    @Test
    fun unservedKindsAreRejectedForBodiesAndTombstones() {
        val scan = WireDoc("scan/x", rev(), JsonObject(emptyMap()), deleted = false)
        assertEquals(listOf("unknown-kind"), codes(apply(scan)))
        assertEquals(listOf("unknown-kind"), codes(apply(tombstone("scan/x"))))
        assertEquals(listOf("unknown-kind"), codes(apply(tombstone("junk"))))
    }

    @Test
    fun caseClashAndBadRevisionsAreRejected() {
        val clash = WireDoc("profile/Desk", rev(), DocumentCodec.write(profile("Desk")), false)
        assertEquals(listOf("conflict"), codes(apply(clash)))
        val far = rev(t = now + Contract.MAX_FUTURE_SKEW_MS + 1)
        assertEquals(listOf("invalid"), codes(apply(incoming(list("a"), far))))
        assertEquals(listOf("invalid"), codes(apply(tombstone("timer"))))
        assertTrue(events.isEmpty())
    }

    @Test
    fun aRefusedDeleteIsKeptAndAnnouncedAsLocal() {
        apply(incoming(list("only")))
        events.clear()
        val newer = Revision(now + 2, phone)
        assertEquals(ApplyResult.Kept("notes/only", newer), apply(tombstone("notes/only", rev(t = now + 1))).single())
        assertEquals(list("only"), documents.get("notes/only"))
        assertEquals(listOf(listOf("notes/only") to true), events)
    }

    @Test
    fun aTombstoneForAnUntouchedShippedProfileIsIgnored() {
        val result = apply(tombstone("profile/desk")).single()
        assertEquals(ApplyResult.Ignored("profile/desk", rev()), result)
        assertNull(documents.row("profile/desk"))
    }

    @Test
    fun aFailedWriteLosesOnlyItsOwnDocument() {
        failWrite = "notes/a"
        val results = apply(incoming(list("a")), incoming(list("b")))
        assertEquals("storage-failed", (results[0] as ApplyResult.Rejected).code)
        assertTrue(results[1] is ApplyResult.Applied)
        assertEquals(listOf(listOf("notes/b") to false), events)
    }

    @Test
    fun documentsApplyInKindOrderWithUpsertsFirst() {
        apply(incoming(list("old")))
        val results = apply(tombstone("notes/old", rev(t = now + 1)), incoming(list("new")))
        assertEquals(listOf("notes/new", "notes/old"), results.map { it.id })
        assertTrue(results.all { it is ApplyResult.Applied })
    }

    @Test
    fun theManifestRepairsRevisionsTooFarAheadOfThePeer() {
        val later = now
        now += 3_600_000
        documents.commit(listOf(put(list("a"))))
        now = later
        assertEquals(Revision(later + 3_600_000, phone), documents.manifest(null).getValue("notes/a").rev)
        assertEquals(Revision(later, phone), documents.manifest(emptyMap()).getValue("notes/a").rev)
        assertEquals(Revision(later, phone), documents.row("notes/a")!!.rev)
    }

    @Test
    fun theManifestForgetsOldTombstones() {
        documents.commit(listOf(put(list("a")), put(list("b"))))
        documents.commit(listOf(DocChange.Delete("notes/a")))
        now += Contract.TOMBSTONE_LIFETIME_MS + 1000
        assertEquals(setOf("notes/b"), documents.manifest(null).keys)
        assertNull(documents.row("notes/a"))
    }
}
