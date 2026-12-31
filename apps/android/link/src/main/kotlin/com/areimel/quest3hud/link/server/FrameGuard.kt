// The limit on a WebSocket frame, kept before the bytes reach Ktor. Ktor checks the length too, but takes
// one with its top bit set for a negative number, which passes, and then collects up to 2 GB.
package com.areimel.quest3hud.link.server

import java.io.FilterInputStream
import java.io.InputStream

private const val LONGEST_HEADER = 14

/**
 * Passes frames on as they are. Of one over [limit] only the header goes through, saying a length that Ktor
 * answers with close code 1009, and then the stream is at its end. Used by one reader.
 */
internal class FrameGuard(input: InputStream, private val limit: () -> Long) : FilterInputStream(input) {
    private val header = ByteArray(LONGEST_HEADER)
    private var headerSize = 0
    private var payloadLeft = 0L
    private var ended = false

    override fun read(): Int {
        val one = ByteArray(1)
        return if (read(one, 0, 1) < 0) -1 else one[0].toInt() and 0xff
    }

    override fun read(target: ByteArray, offset: Int, length: Int): Int {
        if (ended) return -1
        val count = super.read(target, offset, length)
        var at = offset
        while (at < offset + count) {
            if (payloadLeft > 0) {
                val skipped = minOf(payloadLeft, (offset + count - at).toLong())
                payloadLeft -= skipped
                at += skipped.toInt()
                continue
            }
            // The first byte of a 64-bit length may not have its top bit set (RFC 6455, 5.2).
            if (headerSize == 2 && lengthCode() == 127 && target[at] < 0) target[at] = 0x7f
            header[headerSize++] = target[at++]
            if (headerSize < 2 || headerSize < 2 + lengthBytes() + maskBytes()) continue
            headerSize = 0
            payloadLeft = payloadLength()
            if (payloadLeft > limit()) {
                ended = true
                return at - offset
            }
        }
        return count
    }

    private fun lengthCode() = header[1].toInt() and 0x7f
    private fun maskBytes() = if (header[1] < 0) 4 else 0
    private fun lengthBytes() = when (lengthCode()) {
        126 -> 2
        127 -> 8
        else -> 0
    }

    private fun payloadLength(): Long {
        val size = lengthBytes()
        if (size == 0) return lengthCode().toLong()
        return (2 until 2 + size).fold(0L) { sum, at -> (sum shl 8) or (header[at].toLong() and 0xff) }
    }
}
