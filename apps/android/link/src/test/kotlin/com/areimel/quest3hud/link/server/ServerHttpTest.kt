package com.areimel.quest3hud.link.server

import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.ServerSocket
import java.net.Socket

internal const val UPGRADE = "Upgrade: websocket\r\nConnection: Upgrade\r\n" +
    "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n"

class ServerHttpTest {
    private val fixture = ServerFixture()
    private val sockets = mutableListOf<Socket>()

    @After
    fun stop() {
        sockets.forEach { it.close() }
        fixture.close()
    }

    /** The status line and headers of one request. */
    private fun ask(
        method: String = "GET",
        path: String = "/link",
        host: String = "127.0.0.1:47800",
        headers: String = "",
        port: Int = fixture.port,
    ): String {
        val socket = Socket("127.0.0.1", port).also(sockets::add)
        socket.soTimeout = 5000
        socket.getOutputStream().write("$method $path HTTP/1.1\r\nHost: $host\r\n$headers\r\n".toByteArray())
        val reader = socket.getInputStream().bufferedReader()
        return generateSequence { reader.readLine() }.takeWhile { it.isNotEmpty() }.joinToString("\n")
    }

    private fun status(reply: String) = reply.substringAfter(' ').take(3).toInt()

    @Test
    fun onlyAnUpgradeOfLinkGetsIn() {
        assertEquals(101, status(ask(headers = UPGRADE)))
        assertEquals(426, status(ask()))
        assertEquals(405, status(ask(method = "POST", headers = "Content-Length: 0\r\n")))
        assertEquals(404, status(ask(path = "/v1/models")))
        assertEquals(404, status(ask(path = "/link/", headers = UPGRADE)))
    }

    @Test
    fun webPagesAndNamesAreRefused() {
        assertEquals(403, status(ask(headers = UPGRADE + "Origin: http://127.0.0.1\r\n")))
        assertEquals(403, status(ask(host = "phone.example:47800", headers = UPGRADE)))
        assertEquals(101, status(ask(host = "localhost", headers = UPGRADE)))
    }

    @Test
    fun twoHostHeadersAreABadRequest() {
        assertEquals(400, status(ask(headers = "Host: phone.example\r\n$UPGRADE")))
        assertEquals(400, status(ask(headers = "Host: 127.0.0.1\r\n$UPGRADE")))
    }

    @Test
    fun aNinthUnauthenticatedConnectionWaits() = runBlocking {
        val first = List(8) { ask(headers = UPGRADE) }
        assertTrue(first.all { status(it) == 101 })
        assertEquals(503, status(ask(headers = UPGRADE)))
        sockets.forEach { it.close() }
        until { status(ask(headers = UPGRADE)) == 101 }
    }

    @Test
    fun openConnectionsAreCapped() = runBlocking {
        val small = ServerFixture(maxConnections = 2)
        try {
            val first = List(2) { ask(headers = UPGRADE, port = small.port) }
            assertTrue(first.all { status(it) == 101 })
            assertEquals(503, status(ask(headers = UPGRADE, port = small.port)))
            sockets.forEach { it.close() }
            until { status(ask(headers = UPGRADE, port = small.port)) == 101 }
        } finally {
            small.close()
        }
    }

    @Test
    fun aPeerOutsideTheLocalNetworkIsRefused() {
        val far = ServerFixture(peerAddress = { "203.0.113.7" })
        try {
            val reply = ask(headers = UPGRADE, port = far.port)
            assertEquals(403, status(reply))
            assertTrue(reply.contains("Connection: close", ignoreCase = true))
        } finally {
            far.close()
        }
    }

    @Test
    fun aPeerOutsideTheLocalNetworkIsRefusedAlsoWhenTheServerIsFull() {
        val far = ServerFixture(maxConnections = 0, peerAddress = { "203.0.113.7" })
        try {
            assertEquals(403, status(ask(headers = UPGRADE, port = far.port)))
        } finally {
            far.close()
        }
    }

    @Test
    fun aSilentSocketIsDropped() {
        val socket = Socket("127.0.0.1", fixture.port).also(sockets::add)
        socket.soTimeout = 20_000
        assertEquals(-1, socket.getInputStream().read())
    }

    @Test
    fun theSilenceLimitDoesNotTouchAnOpenLink() = runBlocking {
        fixture.server.startPairing()
        val link = TestHeadset().pairByCode(fixture.port).link
        delay(12_000)
        link.send("""{"type":"ping","sentMs":1}""")
        assertEquals("pong", link.expect("pong").type)
        link.close()
    }

    @Test
    fun aTakenPortIsReportedAndTriedAgain() = runBlocking {
        val taken = ServerSocket(0, 1, java.net.InetAddress.getByName("127.0.0.1"))
        val other = ServerFixture(taken.localPort)
        try {
            val status = other.server.status.value
            assertTrue(!status.listening)
            assertNotNull(status.problem)
            assertEquals(taken.localPort, status.port)
            taken.close()
            until { other.server.status.value.listening }
            assertNull(other.server.status.value.problem)
            assertEquals(taken.localPort, other.port)
        } finally {
            taken.close()
            other.close()
        }
    }

    @Test
    fun stopClosesLinksAndFreesThePort() = runBlocking {
        val port = fixture.port
        fixture.server.startPairing()
        val link = TestHeadset().pairByCode(port).link
        fixture.server.stop()
        assertEquals(1000, link.closeCode())
        assertTrue(!fixture.server.status.value.listening && !fixture.server.status.value.offerOpen)
        ServerSocket(port, 1, java.net.InetAddress.getByName("127.0.0.1")).close()
    }
}
