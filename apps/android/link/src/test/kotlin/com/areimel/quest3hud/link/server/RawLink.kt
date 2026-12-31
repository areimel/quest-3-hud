package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonObject
import java.io.DataInputStream
import java.io.EOFException
import java.net.InetAddress
import java.net.Socket
import java.net.SocketException

/** A WebSocket written by hand: it never answers a close and never closes unless told to. */
internal class RawLink(port: Int, from: String = "127.0.0.1") : Speaker, AutoCloseable {
    private val socket = Socket(InetAddress.getByName("127.0.0.1"), port, InetAddress.getByName(from), 0).apply { soTimeout = 70_000 }
    private val input = DataInputStream(socket.getInputStream())
    val status: Int

    init {
        socket.getOutputStream().write(
            ("GET /link HTTP/1.1\r\nHost: 127.0.0.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n").toByteArray(),
        )
        val head = StringBuilder()
        while (!head.endsWith("\r\n\r\n")) head.append(input.readUnsignedByte().toChar())
        status = head.substring(9, 12).toInt()
    }

    override suspend fun send(text: String): Unit = withContext(Dispatchers.IO) {
        val payload = text.toByteArray()
        require(payload.size < 65536)
        val length = if (payload.size < 126) {
            byteArrayOf((0x80 or payload.size).toByte())
        } else {
            byteArrayOf((0x80 or 126).toByte(), (payload.size shr 8).toByte(), payload.size.toByte())
        }
        // A mask of zeros leaves the payload as it is.
        socket.getOutputStream().write(byteArrayOf(0x81.toByte()) + length + ByteArray(4) + payload)
    }

    /** The opcode and payload of the next frame from the server. */
    private fun frame(): Pair<Int, ByteArray> {
        val opcode = input.readUnsignedByte() and 0x0f
        var size = input.readUnsignedByte() and 0x7f
        if (size == 126) size = input.readUnsignedShort()
        if (size == 127) size = input.readLong().toInt()
        return opcode to ByteArray(size).also(input::readFully)
    }

    override suspend fun expect(vararg types: String): JsonObject = withContext(Dispatchers.IO) {
        var found: JsonObject? = null
        while (found == null) {
            val (opcode, payload) = frame()
            if (opcode != 1) continue
            found = (parseJson(payload.decodeToString()) as JsonObject).takeIf { it.type in types }
        }
        found
    }

    /** Reads until the server has closed the TCP socket; a read that times out throws. */
    suspend fun awaitDropped(): Unit = withContext(Dispatchers.IO) {
        try {
            while (true) frame()
        } catch (e: EOFException) {
            Unit
        } catch (e: SocketException) {
            Unit
        }
    }

    /** Sends [head], then [block] over and over; how many bytes went before a reset, at most [limit]. */
    suspend fun floodUntilReset(head: ByteArray, block: ByteArray, limit: Long): Long = withContext(Dispatchers.IO) {
        var sent = 0L
        try {
            socket.getOutputStream().write(head)
            while (sent < limit) {
                socket.getOutputStream().write(block)
                sent += block.size
            }
        } catch (e: SocketException) {
            Unit
        }
        sent
    }

    override fun close() = socket.close()
}
