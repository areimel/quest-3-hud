package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.Crypto
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CopyableThreadContextElement
import kotlinx.coroutines.DelicateCoroutinesApi
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.Socket
import java.util.concurrent.CountDownLatch
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import kotlin.coroutines.CoroutineContext

/** Many strangers at once, and what the server does when it is short of something. */
class CrowdTest {
    private val fixtures = mutableListOf<ServerFixture>()
    private val links = mutableListOf<RawLink>()

    @After
    fun stop() {
        links.forEach { it.close() }
        fixtures.forEach { it.close() }
    }

    private fun serve(fixture: ServerFixture = ServerFixture()) = fixture.also(fixtures::add)
    private fun link(port: Int, from: String) = RawLink(port, from).also(links::add)

    @Test
    fun eightAddressesCannotKeepTheHeadsetOut() = runBlocking {
        val port = serve().port
        repeat(8) { assertEquals(101, link(port, "127.0.0.${it + 10}").status) }
        assertEquals(503, link(port, "127.0.0.2").status) // they may be headsets about to speak
        delay(2500)
        assertEquals(101, link(port, "127.0.0.2").status)
    }

    @Test
    fun aStrangerAtTheHeadsetsAddressCannotKeepItOut() = runBlocking {
        val port = serve().port
        repeat(8) { assertEquals(101, link(port, "127.0.0.2").status) }
        delay(2500)
        assertEquals(101, link(port, "127.0.0.2").status)
    }

    @Test
    fun oneThatSaidHelloKeepsItsPlaceLonger() = runBlocking {
        val fixture = serve()
        fixture.server.startPairing()
        val headset = link(fixture.port, "127.0.0.2")
        headset.send(
            """{"type":"hello","protocolMin":1,"protocolMax":1,"mode":"pair-code","deviceId":"hs_0123456789abcdef",""" +
                """"deviceName":"Test","appVersion":"test","nonce":"${Crypto.toBase64url(Crypto.randomNonce())}"}""",
        )
        headset.expect("challenge")
        repeat(7) { link(fixture.port, "127.0.0.${it + 10}") }
        delay(2500)
        assertEquals(101, link(fixture.port, "127.0.0.3").status)
        headset.send("""{"type":"auth","proof":"${Crypto.toBase64url(ByteArray(32))}"}""")
        assertEquals("bad-proof", headset.expect("error")["code"].toString().trim('"'))
    }

    /** Others crowd in while the phone is still saving what a proven headset is let in with. */
    @Test
    fun aProvenHeadsetIsNotEvictedWhileItIsLetIn() = runBlocking {
        val saving = CountDownLatch(1)
        val saved = CountDownLatch(1)
        val hold = AtomicBoolean()
        val store = object : MemoryPairingStore() {
            override fun save(headset: PairedHeadset) {
                if (hold.get()) {
                    saving.countDown()
                    saved.await()
                }
                super.save(headset)
            }
        }
        val fixture = serve(ServerFixture(pairing = store))
        fixture.server.startPairing()
        val headset = TestHeadset()
        headset.pairByCode(fixture.port).link.close()
        until { !fixture.server.status.value.connected }

        hold.set(true)
        val resuming = async(Dispatchers.IO) { runCatching { headset.resumeRaw(fixture.port, "127.0.0.2") } }
        try {
            withContext(Dispatchers.IO) { saving.await() }
            repeat(8) { link(fixture.port, "127.0.0.2") }
            repeat(4) { assertEquals(101, link(fixture.port, "127.0.0.3").status) }
        } finally {
            hold.set(false)
            saved.countDown()
        }
        val live = resuming.await().getOrNull()?.also(links::add)
        assertNotNull("the headset was evicted", live)
        live?.send("""{"type":"ping","sentMs":7}""")
        assertNotNull(live?.expect("pong"))
    }

    @Test
    fun acceptingOutlivesAnError() {
        val failures = AtomicInteger(1)
        val fixture = serve(
            ServerFixture(peerAddress = { if (failures.getAndDecrement() > 0) throw OutOfMemoryError("test") else it }),
        )
        Socket("127.0.0.1", fixture.port).use {
            it.soTimeout = 3000
            assertEquals(-1, it.getInputStream().read())
        }
        assertEquals(101, link(fixture.port, "127.0.0.2").status)
    }

    /** Fails the launch of one coroutine, as when no thread can be made. */
    @OptIn(DelicateCoroutinesApi::class, ExperimentalCoroutinesApi::class)
    private class FailsOnce(private val launches: AtomicInteger) : CopyableThreadContextElement<Unit> {
        companion object Key : CoroutineContext.Key<FailsOnce>

        override val key: CoroutineContext.Key<*> get() = Key
        override fun copyForChild(): CopyableThreadContextElement<Unit> =
            if (launches.getAndIncrement() == 1) throw OutOfMemoryError("test") else this

        override fun mergeForChild(overwritingElement: CoroutineContext.Element) = this
        override fun updateThreadContext(context: CoroutineContext) = Unit
        override fun restoreThreadContext(context: CoroutineContext, oldState: Unit) = Unit
    }

    @Test
    fun aConnectionThatCouldNotBeStartedGivesItsPlaceBack() = runBlocking {
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default + FailsOnce(AtomicInteger()))
        val door = FrontDoor("127.0.0.1", 0, 1, scope, LinkLog.None, { "127.0.0.1" }) { delay(5000) }
        door.start()
        try {
            Socket("127.0.0.1", door.port).use {
                it.soTimeout = 3000
                assertEquals(-1, it.getInputStream().read())
            }
            assertEquals(101, link(door.port, "127.0.0.1").status)
        } finally {
            door.close()
            door.dropAll()
        }
    }

    @Test
    fun aCancelledStopStillDropsEveryConnection() = runBlocking {
        val fixture = serve()
        assertEquals(101, link(fixture.port, "127.0.0.2").status) // makes the stop wait
        Socket("127.0.0.1", fixture.port).use { silent ->
            delay(200)
            val stopping = launch { fixture.server.stop() }
            delay(200)
            stopping.cancelAndJoin()
            silent.soTimeout = 1500
            assertEquals(-1, silent.getInputStream().read())
        }
        assertTrue(!fixture.server.status.value.listening)
    }

    /** The headset stops reading, so the server's write blocks; then the phone ends the link. */
    @Test
    fun aBlockedWriteDoesNotOutliveTheClose() = runBlocking {
        val fixture = serve()
        fixture.server.startPairing()
        val link = TestHeadset().pairByCodeRaw(fixture.port).also(links::add)
        val ping = """{"type":"ping","sentMs":1}""".toByteArray()
        val frame = byteArrayOf(0x81.toByte(), (0x80 or ping.size).toByte(), 0, 0, 0, 0) + ping
        val many = ByteArray(frame.size * 1000) { frame[it % frame.size] }
        link.floodUntilReset(ByteArray(0), many, 6_000_000)
        val closing = System.nanoTime()
        fixture.server.forget()
        link.floodUntilReset(ByteArray(0), many, Long.MAX_VALUE)
        val tookMs = (System.nanoTime() - closing) / 1_000_000
        assertTrue("took $tookMs ms", tookMs < 5000)
    }
}
