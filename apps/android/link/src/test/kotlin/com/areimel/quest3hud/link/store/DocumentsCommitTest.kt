package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.docs.Defaults
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class DocumentsCommitTest : DocumentsFixture() {
    @Test
    fun seededContentIsAPlaceholderThatIsNeverSent() {
        documents.seed()
        assertEquals(PLACEHOLDER_REVISION, documents.row("timer")!!.rev)
        assertTrue(documents.manifest(null).isEmpty())
        assertTrue(documents.readForSend(listOf("timer", "prefs")).isEmpty())
        documents.commit(listOf(put(list("mine"))))
        documents.seed()
        assertEquals(setOf("notes/mine"), documents.manifest(null).keys)
    }

    @Test
    fun anyDocumentFromTheHeadsetBeatsAPlaceholder() {
        documents.seed()
        val result = apply(incoming(list("bench"), rev(t = 0))).single()
        assertEquals(ApplyResult.Applied("notes/bench", rev(t = 0)), result)
    }

    @Test
    fun aCommitThatChangesNothingMakesNoRevision() {
        documents.seed()
        assertTrue(documents.commit(listOf(DocChange.Put("timer", Defaults.timer()))).isEmpty())
        assertTrue(documents.commit(listOf(DocChange.Delete("notes/none"))).isEmpty())
        assertEquals(PLACEHOLDER_REVISION, documents.row("timer")!!.rev)
        assertTrue(events.isEmpty())
    }

    @Test
    fun aRevisionFollowsTheStoredOne() {
        apply(incoming(list("a"), rev(t = now + 5000)))
        documents.commit(listOf(put(list("a", line = "new"))))
        assertEquals(Revision(now + 5001, phone), documents.row("notes/a")!!.rev)
    }

    @Test
    fun aRefusedSecondChangeRollsBackTheFirst() {
        documents.commit(listOf(put(list("a"))))
        events.clear()
        assertThrows(Refused::class.java) {
            documents.commit(listOf(put(list("b")), DocChange.Delete("timer")))
        }
        assertNull(documents.row("notes/b"))
        assertTrue(events.isEmpty())
    }

    @Test
    fun oneCommitIsOneEvent() {
        documents.commit(listOf(put(list("a"))))
        events.clear()
        documents.commit(listOf(put(list("b")), DocChange.Delete("notes/a")))
        assertEquals(listOf(listOf("notes/b", "notes/a") to true), events)
        assertEquals(listOf(list("b")), documents.list("notes"))
    }

    @Test
    fun listenersHearAfterTheExclusiveBlock() {
        documents.exclusive {
            documents.commit(listOf(put(list("a"))))
            assertTrue(events.isEmpty())
        }
        assertEquals(listOf(listOf("notes/a") to true), events)
    }

    @Test
    fun deletesThatAreRefused() {
        documents.commit(listOf(put(list("a"))))
        for (id in listOf("timer", "weather", "prefs", "profile/desk", "notes/a", "scan/x", "junk")) {
            assertThrows(id, Refused::class.java) { documents.commit(listOf(DocChange.Delete(id))) }
        }
    }

    @Test
    fun aProfileIdDifferingOnlyInCaseIsRefused() {
        documents.commit(listOf(DocChange.Put("profile/mine", profile("mine"))))
        for (id in listOf("Mine", "Desk")) {
            assertThrows(id, Refused::class.java) {
                documents.commit(listOf(DocChange.Put("profile/$id", profile(id))))
            }
        }
        documents.commit(listOf(DocChange.Delete("profile/mine")))
        assertThrows(Refused::class.java) {
            documents.commit(listOf(DocChange.Put("profile/MINE", profile("MINE"))))
        }
    }

    @Test
    fun placeholderListsGoOnlyWhenAnotherListStays() {
        documents.seed()
        val seeded = documents.list("notes").size
        documents.dropPlaceholderNoteLists()
        assertEquals(seeded, documents.list("notes").size)
        apply(incoming(list("theirs")))
        events.clear()
        documents.dropPlaceholderNoteLists()
        assertEquals(listOf(list("theirs")), documents.list("notes"))
        assertEquals(false, events.single().second)
    }
}
