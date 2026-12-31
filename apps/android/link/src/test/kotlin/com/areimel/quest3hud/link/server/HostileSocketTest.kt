package com.areimel.quest3hud.link.server

import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import java.io.File
import java.io.IOException
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.Socket
import java.net.SocketTimeoutException
import java.nio.file.Files
import java.util.concurrent.CompletableFuture
import java.util.concurrent.TimeUnit
import java.util.concurrent.TimeoutException

/** What a misbehaving device on the same Wi-Fi may do to the server, with plain TCP sockets. */
class HostileSocketTest {
    private val fixtures = mutableListOf<ServerFixture>()
    private val sockets = mutableListOf<Socket>()

    @After
    fun stop() {
        sockets.forEach { it.close() }
        fixtures.forEach { it.close() }
    }

    private fun serve(fixture: ServerFixture = ServerFixture()) = fixture.also(fixtures::add)

    /** Every 127/8 address is this machine's, so [from] makes a peer of its own. */
    private fun open(port: Int, from: String = "127.0.0.1", to: String = "127.0.0.1"): Socket {
        val local = if (to.startsWith("127.")) InetAddress.getByName(from) else null
        return Socket(InetAddress.getByName(to), port, local, 0).also(sockets::add).apply { soTimeout = 15_000 }
    }

    private fun Socket.say(text: String) = getOutputStream().write(text.toByteArray())

    private fun Socket.upgrade(): Int? {
        say("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\n$UPGRADE\r\n")
        return status()
    }

    /** The status of the reply, or null if the server just closed. */
    private fun Socket.status(): Int? = try {
        val line = StringBuilder()
        while (!line.endsWith("\r\n")) line.append(getInputStream().read().also { if (it < 0) throw IOException() }.toChar())
        line.substring(9, 12).toInt()
    } catch (e: IOException) {
        null
    }

    /** Reads what is left; whether the server closed within half a second. */
    private fun Socket.hasEnded(): Boolean = try {
        soTimeout = 500
        while (getInputStream().read() >= 0) Unit
        true
    } catch (e: SocketTimeoutException) {
        false
    } catch (e: IOException) {
        true
    }

    /** Runs [step] until the server resets the connection; how often it ran, or null if it never was reset. */
    private fun untilReset(seconds: Long, step: (Int) -> Unit): Int? {
        val ran = CompletableFuture<Int>()
        val thread = Thread {
            var count = 0
            try {
                while (!Thread.currentThread().isInterrupted) step(count++)
            } catch (e: IOException) {
                ran.complete(count)
            } catch (e: InterruptedException) {
                Unit
            }
        }.apply { isDaemon = true; start() }
        return try {
            ran.get(seconds, TimeUnit.SECONDS)
        } catch (e: TimeoutException) {
            thread.interrupt()
            null
        }
    }

    @Test
    fun endlessHeadersAreCutOff() {
        val socket = open(serve().port)
        socket.say("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\n")
        val kilobyte = ("X-Filler: " + "a".repeat(1012) + "\r\n").toByteArray()
        val sent = untilReset(5) { count ->
            check(count < 65_536) { "64 MiB of headers were taken" }
            socket.getOutputStream().write(kilobyte)
        }
        assertNotNull("the server went on taking headers", sent)
    }

    @Test
    fun headersThatDripAreCutOffAtTheDeadline() {
        val socket = open(serve().port)
        socket.say("GET /link HTTP/1.1\r\n")
        val sent = untilReset(14) {
            socket.say("a")
            Thread.sleep(250)
        }
        assertNotNull("the server kept a socket that never finished its headers", sent)
    }

    @Test
    fun aSilentSocketIsClosedInBothDirections() {
        val socket = open(serve().port)
        assertEquals(-1, socket.getInputStream().read())
        val sent = untilReset(3) {
            socket.say("a")
            Thread.sleep(50)
        }
        assertNotNull("the server closed only its own side", sent)
    }

    @Test
    fun theBodyOfARefusedRequestIsNotKept() {
        val socket = open(serve().port)
        socket.say("POST /v1/models HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 900000000\r\n\r\n")
        assertEquals(404, socket.status())
        val block = ByteArray(65_536)
        assertNotNull("the server kept the request open", untilReset(5) { socket.getOutputStream().write(block) })
    }

    /** Counts descriptors, so Linux only. */
    @Test
    fun aRefusedRequestLeavesNothingBehindWhenItsClientGoes() = runBlocking {
        fun openSockets() = File("/proc/self/fd").listFiles().orEmpty()
            .count { runCatching { Files.readSymbolicLink(it.toPath()).toString().startsWith("socket:") }.getOrDefault(false) }
        assumeTrue(File("/proc/self/fd").isDirectory)
        val port = serve().port
        val before = openSockets()
        repeat(20) {
            val socket = open(port)
            socket.say("POST /v1/models HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 900000000\r\n\r\n")
            assertEquals(404, socket.status())
            // More than the server may buffer, so that it is stuck in the middle of the body.
            val writer = Thread { runCatching { socket.getOutputStream().write(ByteArray(16_000_000)) } }.apply { start() }
            delay(50)
            socket.close()
            writer.join(5000)
        }
        delay(3000)
        val left = openSockets() - before
        assertTrue("$left sockets are left", left <= 2)
    }

    @Test
    fun aRequestForTheLinkWithABodyIsRefused() {
        val port = serve().port
        for (body in listOf("Content-Length: 5", "Transfer-Encoding: chunked")) {
            val socket = open(port)
            socket.say("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\n$body\r\n$UPGRADE\r\n")
            assertEquals(body, 400, socket.status())
        }
    }

    @Test
    fun aHeaderHiddenBehindAControlByteIsRefused() {
        val port = serve().port
        for (hidden in listOf("a\nOrigin: https://example.org", "a\rHost: phone.example", "a\u0000b", "a\n\nb")) {
            val socket = open(port)
            socket.say("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\nX-Test: $hidden\r\n$UPGRADE\r\n")
            assertEquals(400, socket.status())
        }
    }

    @Test
    fun theWebSocketHeadersMustBeWellFormed() {
        val port = serve().port
        val key = "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
        val version = "Sec-WebSocket-Version: 13\r\n"
        val wrong = listOf(
            version, "${version}Sec-WebSocket-Key: ???\r\n", "${version}Sec-WebSocket-Key: AAAA\r\n",
            version + key + key, version + version + key,
        )
        for (headers in wrong) {
            val socket = open(port)
            socket.say("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n$headers\r\n")
            assertEquals(headers, 400, socket.status())
        }
    }

    @Test
    fun oneAddressCannotKeepAnotherOut() {
        val port = serve().port
        val crowd = List(8) { open(port).also { assertEquals(101, it.upgrade()) } }
        val headset = open(port, from = "127.0.0.2")
        assertEquals(101, headset.upgrade())
        // The crowd's oldest made room, and it cannot take the place back.
        assertTrue(crowd.first().hasEnded())
        assertFalse(crowd.last().hasEnded())
        assertEquals(503, open(port).upgrade())
        assertFalse(headset.hasEnded())
    }

    @Test
    fun oneAddressCannotFillTheServerWithSilentSockets() {
        val port = serve(ServerFixture(maxConnections = 4)).port
        repeat(4) { open(port) }
        assertEquals(101, open(port, from = "127.0.0.2").upgrade())
    }

    @Test
    fun aFarPeerIsClosedBeforeItSaysAnything() {
        val socket = open(serve(ServerFixture(peerAddress = { "203.0.113.7" })).port)
        socket.soTimeout = 3000
        while (socket.getInputStream().read() >= 0) Unit
    }

    /** Skips the test on a machine that is on no local network. */
    private fun ownAddress(): String {
        val found = NetworkInterface.getNetworkInterfaces().toList()
            .filter { it.isUp && !it.isLoopback }
            .flatMap { it.inetAddresses.toList() }
            .firstOrNull { it is Inet4Address && it.isSiteLocalAddress }
        assumeTrue("this machine has no second address", found != null)
        return checkNotNull(found?.hostAddress)
    }

    @Test
    fun aConnectionToAnAddressTheAppOffersIsServed() {
        val own = ownAddress()
        val port = serve(ServerFixture(listenHost = "0.0.0.0", addresses = listOf(own))).port
        assertEquals(101, open(port, to = own).upgrade())
    }

    /** As a phone's mobile-data address: the server listens on it, but the app does not offer it. */
    @Test
    fun aConnectionToAnAddressTheAppDoesNotOfferIsClosed() {
        val other = ownAddress()
        val port = serve(ServerFixture(listenHost = "0.0.0.0")).port
        assertEquals(101, open(port).upgrade())
        assertTrue(open(port, to = other).upgrade() in listOf(null, 403))
    }

    @Test
    fun onlyIpv4IsServed() {
        val port = serve(ServerFixture(listenHost = "0.0.0.0")).port
        val status = try {
            open(port, from = "::1", to = "::1").upgrade()
        } catch (e: IOException) {
            null
        }
        assertTrue("answered $status", status == null || status == 403)
    }

    @Test
    fun stoppingTakesNoLongerWithMoreSilentLinks() = runBlocking {
        val fixture = serve()
        repeat(8) { assertEquals(101, open(fixture.port).upgrade()) }
        val began = System.nanoTime()
        fixture.server.stop()
        val tookMs = (System.nanoTime() - began) / 1_000_000
        assertTrue("took $tookMs ms", tookMs < 1400)
    }
}
