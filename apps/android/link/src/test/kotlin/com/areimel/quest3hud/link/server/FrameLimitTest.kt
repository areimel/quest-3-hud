package com.areimel.quest3hud.link.server

import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.net.Socket

private const val BLOCK = 65_536

/** Well above what the kernel's own buffers take on loopback before a reset shows. */
private const val FEW_BYTES = 12L * 1024 * 1024
private const val MANY_BYTES = 128L * 1024 * 1024

/** A frame that says it is long costs the server no more than its header, whichever way it says so. */
class FrameLimitTest {
    private val fixture = ServerFixture()

    @After
    fun stop() = fixture.close()

    /** Sends [head], then [block] over and over; how many bytes went before the server reset the socket. */
    private fun taken(head: ByteArray, block: ByteArray = ByteArray(BLOCK)): Long {
        Socket("127.0.0.1", fixture.port).use { socket ->
            val output = socket.getOutputStream()
            output.write("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\n$UPGRADE\r\n".toByteArray())
            check(socket.getInputStream().read() == 'H'.code)
            var sent = 0L
            try {
                output.write(head)
                while (sent < MANY_BYTES) {
                    output.write(block)
                    sent += block.size
                }
            } catch (e: IOException) {
                return sent
            }
            return sent
        }
    }

    private fun assertCutOff(what: String, head: ByteArray, block: ByteArray = ByteArray(BLOCK)) {
        val sent = taken(head, block)
        println("$what: ${sent / 1024} KiB before the reset")
        assertTrue("$what: the server took ${sent / 1024} KiB", sent < FEW_BYTES)
    }

    private fun bytes(vararg values: Int) = ByteArray(values.size) { values[it].toByte() }

    @Test
    fun aNegativeLength() =
        assertCutOff("top bit set", bytes(0x81, 0xFF, 0x80, 0, 0, 0, 0x7F, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0))

    @Test
    fun aLongLength() {
        assertCutOff("64-bit", bytes(0x81, 0xFF, 0, 0, 0, 0, 0x7F, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0))
        assertCutOff("low half zero", bytes(0x81, 0xFF, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0))
        assertCutOff("16-bit", bytes(0x81, 0xFE, 0xFF, 0xFF, 0, 0, 0, 0))
    }

    @Test
    fun smallFragmentsOfALongMessage() {
        val fragment = bytes(0x00, 0xFE, 0x0F, 0xA0, 0, 0, 0, 0) + ByteArray(4000)
        assertCutOff("fragments", bytes(0x01, 0x80, 0, 0, 0, 0), fragment)
    }

    @Test
    fun aNegativeLengthAfterWelcome() = runBlocking {
        fixture.server.startPairing()
        val link = TestHeadset().pairByCodeRaw(fixture.port)
        link.use {
            val sent = it.floodUntilReset(
                bytes(0x81, 0xFF, 0x80, 0, 0, 0, 0x7F, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0), ByteArray(BLOCK), MANY_BYTES,
            )
            println("after welcome: ${sent / 1024} KiB before the reset")
            assertTrue("the server took ${sent / 1024} KiB", sent < FEW_BYTES)
        }
    }
}
