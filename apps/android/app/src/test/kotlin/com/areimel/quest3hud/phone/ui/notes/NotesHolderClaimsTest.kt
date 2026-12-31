package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.SeenLine
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.phone.ui.HolderFixture
import com.areimel.quest3hud.phone.ui.Message
import com.areimel.quest3hud.phone.ui.showLatest
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.delay
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Test

/** Review claims about the notes screen. */
class NotesHolderClaimsTest {
    private val fixture = HolderFixture()
    private val holder = NotesHolder(fixture.documents, fixture.actions, fixture.scope)

    private val x = NoteLine("X", isCheckbox = true, done = false)
    private val y = NoteLine("Y", isCheckbox = true, done = false)

    private fun put(id: String, name: String, vararg lines: NoteLine) {
        fixture.documents.commit(listOf(DocChange.Put("notes/$id", NoteList(id, name, lines.toList()))))
    }

    private fun seen(index: Int) = SeenLine.of(lines(), index)

    private fun lines(id: String = "shop") = (fixture.documents.get("notes/$id") as NoteList).lines

    /**
     * Holds the store's lock so that edits stay pending; returns the release. Until then the test must not
     * read the store. The hold gives up by itself, so a mistake fails instead of hanging the build.
     */
    private fun holdStore(): () -> Unit {
        val held = CountDownLatch(1)
        val release = CountDownLatch(1)
        val holderThread = thread {
            fixture.documents.exclusive {
                held.countDown()
                release.await(5, TimeUnit.SECONDS)
            }
        }
        held.await()
        return {
            release.countDown()
            holderThread.join()
        }
    }

    @Test
    fun aDeletedTwinIsNotSwappedForTheOther() = fixture.run {
        put("shop", "Shop", x, y, x)
        holder.startEdit("shop", seen(2))
        holder.typeEdit("Changed")
        put("shop", "Shop", x, y)
        holder.saveEdit()?.join()
        assertEquals(listOf(x, y), lines())
    }

    @Test
    fun anAddForADeletedListDoesNotLandInOneNamedLikeItsId() = fixture.run {
        put("other", "shop", y)
        holder.typeDraft("Eggs")
        holder.add("shop", true)
        delay(300)
        assertEquals(listOf(y), lines("other"))
    }

    @Test
    fun aDeleteForAListAlreadyGoneDoesNotRemoveOneNamedLikeItsId() = fixture.run {
        put("other", "shop", y)
        put("keep", "Keep", x)
        holder.deleteList("shop").join()
        assertNotNull("a list named like the id was deleted", fixture.documents.get("notes/other"))
    }

    @Test
    fun aRenameForAListAlreadyGoneDoesNotRenameOneNamedLikeItsId() = fixture.run {
        put("other", "shop", y)
        holder.startRename(NoteList("shop", "Shop", emptyList()))
        holder.typeName("Market")
        holder.saveName()?.join()
        assertEquals("shop", (fixture.documents.get("notes/other") as NoteList).name)
    }

    @Test
    fun anOldSaveDoesNotCloseANewerDialog() = fixture.run {
        put("shop", "Shop", x, y)
        val first = seen(0)
        val second = seen(1)
        val release = holdStore()
        holder.startEdit("shop", first)
        holder.typeEdit("First")
        val saving = holder.saveEdit()
        holder.cancelEdit()
        holder.startEdit("shop", second)
        release()
        saving?.join()
        assertNotNull("the newer dialog was closed", holder.editing.value)
    }

    @Test
    fun nothingTypedWhileSavingIsSilentlyDropped() = fixture.run {
        put("shop", "Shop", x)
        val shown = seen(0)
        val release = holdStore()
        holder.startEdit("shop", shown)
        holder.typeEdit("First")
        val saving = holder.saveEdit()
        holder.typeEdit("First and more")
        val typed = holder.editing.value?.text
        release()
        saving?.join()
        assertEquals("the field took text that is then thrown away", "First", typed)
    }

    @Test
    fun aSlowAddDoesNotClearTheDraftOfAnotherList() = fixture.run {
        put("shop", "Shop")
        put("work", "Work")
        val release = holdStore()
        holder.open("shop")
        holder.typeDraft("Same")
        holder.add("shop", true)
        holder.open("work")
        holder.typeDraft("Same")
        release()
        delay(500)
        assertEquals("Same", holder.draft.value)
    }

    @Test
    fun theTextOfALineTheHeadsetRemovedCanStillBeSaved() = fixture.run {
        put("shop", "Shop", x)
        holder.startEdit("shop", seen(0))
        holder.typeEdit("Typed")
        put("shop", "Shop", y)
        holder.saveEdit()?.join()
        holder.addEditAsNew()?.join()
        assertEquals(listOf(y, NoteLine("Typed", isCheckbox = true, done = false)), lines())
    }

    @Test
    fun aNewerMessageReplacesTheOneOnScreen() = fixture.run {
        var firstLeftOnItsOwn = false
        flow {
            emit(Message(text = "first"))
            delay(50)
            emit(Message(text = "second"))
        }.showLatest { message ->
            // The first stays on screen, as a snackbar does.
            if (message.text == "first") {
                delay(1_000)
                firstLeftOnItsOwn = true
            }
            false
        }
        assertFalse("the second message waited behind the first", firstLeftOnItsOwn)
    }
}
