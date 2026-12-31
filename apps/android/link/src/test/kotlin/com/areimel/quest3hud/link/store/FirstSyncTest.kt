package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

private const val PHONE = "ph_8899aabbccddeeff"
private const val HEADSET = "hs_0011223344556677"
private const val ID = "notes/to-do"
private const val NOW = 1798675200000L

/** What a phone edits before it has synced with any headset (protocol 12). */
class FirstSyncTest {
    private val store = MemoryDocStore()
    private val history = MemorySyncHistory()
    private fun open() = Documents(store, PHONE, history) { NOW }.apply { seed() }
    private val documents = open()

    private fun sample(line: String) = NoteList("to-do", "To-do", listOf(NoteLine(line, isCheckbox = false, done = false)))

    private fun Documents.edit(line: String): Revision {
        commit(listOf(DocChange.Put(ID, sample(line))))
        return row(ID)!!.rev
    }

    private fun peer(line: String, rev: Revision) = WireDoc(ID, rev, DocumentCodec.write(sample(line)), deleted = false)

    @Test
    fun realContentOfTheHeadsetWins() {
        val mine = documents.edit("sample ticked")
        val theirs = Revision(NOW - 86_400_000, HEADSET)
        assertEquals(listOf(ID), diffManifests(documents.manifest(mapOf(ID to theirs)), mapOf(ID to theirs)).expect)
        assertTrue(compareRevisions(theirs, mine) > 0)
        assertTrue(documents.applyRemote(listOf(peer("real", theirs))).single() is ApplyResult.Applied)
        assertEquals(sample("real"), documents.get(ID))
    }

    @Test
    fun thePhonesEditBeatsUntouchedContent() {
        val mine = documents.edit("edited")
        val theirs = Revision(0, HEADSET)
        assertEquals(Revision(1, PHONE), mine)
        assertTrue(documents.applyRemote(listOf(peer("sample", theirs))).single() is ApplyResult.Ignored)
        assertTrue(ID in diffManifests(documents.manifest(mapOf(ID to theirs)), mapOf(ID to theirs)).send)
        assertEquals(sample("edited"), documents.get(ID))
    }

    @Test
    fun editsBeforeTheFirstSyncStillIncrease() {
        assertEquals(1L, documents.edit("one").t)
        assertEquals(2L, documents.edit("two").t)
    }

    @Test
    fun aDeleteBeforeTheFirstSyncIsStillThereToSend() {
        documents.commit(listOf(DocChange.Delete(ID)))
        assertTrue(documents.manifest(emptyMap()).getValue(ID).deleted)
        assertTrue(documents.readForSend(listOf(ID)).single().deleted)
    }

    @Test
    fun afterTheFirstSyncEditsUseLinkTimeAlsoAfterARestart() {
        documents.markSynced()
        assertEquals(Revision(NOW, PHONE), documents.edit("one"))
        assertEquals(Revision(NOW + 1, PHONE), open().edit("two"))
    }

    private fun unreadable(rev: Revision) = WireDoc(ID, rev, JsonObject(emptyMap()), deleted = false)

    @Test
    fun editsOfADocumentTheHeadsetCouldNotGiveUsStillLoseToIt() {
        val theirs = Revision(NOW - 86_400_000, HEADSET)
        assertTrue(documents.applyRemote(listOf(unreadable(theirs))).single() is ApplyResult.Rejected)
        documents.markSynced()
        assertTrue(compareRevisions(theirs, documents.edit("one")) > 0)
        // Also the edit after it, and after a restart.
        assertTrue(compareRevisions(theirs, open().edit("two")) > 0)
    }

    @Test
    fun aPreSyncEditStaysLowWhenTheHeadsetsVersionCouldNotBeRead() {
        documents.edit("one")
        val theirs = Revision(NOW - 86_400_000, HEADSET)
        documents.applyRemote(listOf(unreadable(theirs)))
        documents.markSynced()
        assertTrue(compareRevisions(theirs, documents.edit("two")) > 0)
    }

    @Test
    fun onceTheHeadsetsVersionIsReadEditsUseLinkTimeAgain() {
        documents.applyRemote(listOf(unreadable(Revision(NOW - 2000, HEADSET))))
        documents.markSynced()
        documents.applyRemote(listOf(peer("real", Revision(NOW - 1000, HEADSET))))
        assertEquals(Revision(NOW, PHONE), open().edit("mine"))
    }

    @Test
    fun aDeleteFromBeforeTheFirstSyncOutlivesIt() {
        documents.commit(listOf(DocChange.Delete(ID)))
        documents.markSynced()
        // The link may have dropped before the headset got it: the next manifest still lists it.
        assertTrue(documents.manifest(emptyMap())[ID]?.deleted == true)
    }

    @Test
    fun havingSyncedIsWrittenAgainAfterALostWrite() {
        val saved = MemorySyncHistory()
        var writes = 0
        val lossy = object : SyncHistory by saved {
            override var everSynced: Boolean
                get() = saved.everSynced
                set(value) {
                    if (writes++ > 0) saved.everSynced = value
                }
        }
        val phone = Documents(store, PHONE, lossy) { NOW }
        phone.markSynced()
        phone.markSynced()
        assertTrue(saved.everSynced)
    }
}
