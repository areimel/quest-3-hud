@file:OptIn(ExperimentalCoroutinesApi::class)

package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Shipped
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.wire.LinkError
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.Ping
import com.areimel.quest3hud.link.wire.Pong
import com.areimel.quest3hud.link.wire.SyncAck
import com.areimel.quest3hud.link.wire.SyncDocs
import com.areimel.quest3hud.link.wire.SyncDone
import com.areimel.quest3hud.link.wire.SyncManifest
import com.areimel.quest3hud.link.wire.SyncReject
import com.areimel.quest3hud.link.wire.Unpair
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.currentTime
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

private const val HEADSET = "hs_0011223344556677"
private const val PHONE = "ph_0011223344556677"

class SyncSessionTest {
    private val sent = mutableListOf<LinkMessage>()
    private val closed = mutableListOf<Int>()
    private val statuses = mutableListOf<SyncStatus>()
    private var unpaired = 0
    private lateinit var documents: Documents
    private lateinit var session: SyncSession

    private fun TestScope.start() {
        val clock = LinkClock(ownClock())
        documents = Documents(MemoryDocStore(), PHONE, clock::now)
        documents.seed()
        val feed = SensorFeed(FakeSensors(), clock, backgroundScope, sent::add)
        session = SyncSession(
            documents, clock, feed, backgroundScope, sent::add, closed::add, statuses::add, { unpaired++ }, LinkLog.None,
        )
        session.start()
    }

    private fun note(id: String, text: String = "one") = NoteList(id, id, listOf(NoteLine(text, false, false)))

    private fun wire(id: String, body: NoteList, t: Long = BASE_MS) =
        WireDoc(id, Revision(t, HEADSET), DocumentCodec.write(body), false)

    /** The headset has nothing and sends nothing; both sides are then live and all is acknowledged. */
    private suspend fun TestScope.sync() {
        session.receive(SyncManifest(emptyMap()))
        session.receive(SyncDone(0))
        for (docs in sent.of<SyncDocs>()) session.receive(SyncAck(docs.seq))
        sent.clear()
    }

    @Test
    fun sendsAllFiveKindsAndTakesTheHeadsets() = runTest {
        start()
        // Untouched defaults are never sent, so one of each kind is edited first.
        documents.commit(
            listOf(
                DocChange.Put("profile/mine", Shipped.profiles().first().copy(id = "mine")),
                DocChange.Put("notes/mine", note("mine")),
                DocChange.Put("timer", Defaults.timer().copy(label = "Tea")),
                DocChange.Put("weather", Defaults.weather().copy(unit = "Fahrenheit")),
                DocChange.Put("prefs", Defaults.prefs().copy(use24Hour = false)),
            ),
        )
        session.receive(SyncManifest(emptyMap()))
        val ids = sent.of<SyncDocs>().flatMap { it.docs }.map { it.id }
        assertEquals(Contract.phoneDocumentKinds.toSet(), ids.map { it.substringBefore('/') }.toSet())
        assertEquals(ids.size, sent.of<SyncDone>().single().count)

        session.receive(SyncDocs(1, listOf(wire("notes/theirs", note("theirs")))))
        session.receive(SyncDone(1))
        assertEquals(1, sent.of<SyncAck>().single().seq)
        assertTrue(statuses.last().live)
        assertTrue(documents.get("notes/theirs") != null)
    }

    @Test
    fun refusesAScanAndDoesNotEchoWhatItApplied() = runTest {
        start()
        sync()
        val scan = WireDoc("scan/abc", Revision(BASE_MS, HEADSET), null, true)
        session.receive(SyncDocs(1, listOf(scan, wire("notes/theirs", note("theirs")))))
        advanceTimeBy(1000)
        assertEquals("unknown-kind", sent.of<SyncReject>().single().docs.single().code)
        assertEquals(0, sent.of<SyncDocs>().size)
    }

    @Test
    fun aLocalCommitGoesOnceAfterTheQuietAsOneMessage() = runTest {
        start()
        sync()
        documents.commit(listOf(DocChange.Put("notes/a", note("a")), DocChange.Put("notes/b", note("b"))))
        advanceTimeBy(249)
        assertEquals(0, sent.size)
        advanceTimeBy(2000)
        assertEquals(listOf("notes/a", "notes/b"), sent.of<SyncDocs>().single().docs.map { it.id })
    }

    @Test
    fun aRefusedDeleteIsSentBack() = runTest {
        start()
        val id = "profile/${Contract.DEFAULT_PROFILE_ID}"
        val edited = Shipped.profiles().first { it.id == Contract.DEFAULT_PROFILE_ID }.copy(name = "Mine")
        documents.commit(listOf(DocChange.Put(id, edited)))
        sync()
        val delete = WireDoc(id, Revision(BASE_MS + 1, HEADSET), null, true)
        session.receive(SyncDocs(1, listOf(delete)))
        advanceTimeBy(300)
        val back = sent.of<SyncDocs>().single().docs.single()
        assertEquals(delete.id, back.id)
        assertTrue(!back.deleted && back.rev.t > delete.rev.t)
    }

    @Test
    fun anOverdueAckCloses() = runTest {
        start()
        documents.commit(listOf(DocChange.Put("notes/mine", note("mine"))))
        session.receive(SyncManifest(emptyMap()))
        advanceTimeBy(Contract.ACK_TIMEOUT_MS + 1)
        assertEquals("timeout", sent.of<LinkError>().single().code)
        assertEquals(listOf(Contract.Close.TIMEOUT), closed)
    }

    @Test
    fun silenceCloses() = runTest {
        start()
        advanceTimeBy(Contract.DEAD_AFTER_MS - 1)
        assertEquals(emptyList<Int>(), closed)
        advanceTimeBy(2)
        assertEquals(listOf(Contract.Close.TIMEOUT), closed)
    }

    private fun TestScope.startPhoneTimer() = documents.commit(
        listOf(DocChange.Put("timer", Defaults.timer().copy(running = true, anchorUtcMs = BASE_MS + currentTime))),
    )

    private fun timer() = documents.get("timer") as TimerState

    @Test
    fun aTimerTheHeadsetLacksMovesWithLinkTime() = runTest {
        start()
        startPhoneTimer()
        val before = documents.row("timer")!!.rev
        session.receive(Ping(1, BASE_MS + 60_000))
        session.receive(SyncManifest(emptyMap()))
        assertEquals(BASE_MS + 60_000, timer().anchorUtcMs)
        val out = sent.of<SyncDocs>().flatMap { it.docs }.single { it.id == "timer" }
        assertEquals(Revision(before.t + 1, PHONE), out.rev)
        assertEquals(DocumentCodec.write(timer()), out.body)
    }

    @Test
    fun aTimerTheHeadsetHasIsLeftToTheHeadset() = runTest {
        start()
        startPhoneTimer()
        val before = documents.row("timer")!!
        session.receive(Ping(1, BASE_MS + 60_000))
        session.receive(SyncManifest(mapOf("timer" to before.rev)))
        assertEquals(before, documents.row("timer"))
    }

    @Test
    fun pongCarriesThePhonesOwnClock() = runTest {
        start()
        session.receive(Ping(7, BASE_MS + 60_000))
        runCurrent()
        assertEquals(Pong(7, BASE_MS), sent.single())
    }

    @Test
    fun unpairClosesAndNothingFollows() = runTest {
        start()
        sync()
        val reports = statuses.size
        session.receive(Unpair)
        documents.commit(listOf(DocChange.Put("weather", Defaults.weather().copy(unit = "Fahrenheit"))))
        session.receive(Ping(1, null))
        advanceTimeBy(Contract.DEAD_AFTER_MS * 2)
        assertEquals(1, unpaired)
        assertEquals(listOf(Contract.Close.UNPAIRED), closed)
        assertEquals(0, sent.size)
        assertEquals(reports, statuses.size)
    }
}
