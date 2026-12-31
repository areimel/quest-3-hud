// The head of the one HTTP request a connection may make. Nothing after it is read.
package com.areimel.quest3hud.link.server

import java.io.EOFException
import java.io.InputStream

/** The TypeScript server's `maxHeaderSize` (core/src/link/listener.ts). A headset sends about 200 bytes. */
private const val MAX_HEAD_BYTES = 8192
private const val HEAD_END = "\r\n\r\n"
private val HEADER_NAME = Regex("[!#$%&'*+.^_`|~0-9A-Za-z-]+")

internal class RequestHead(val method: String, val target: String, private val headers: List<Pair<String, String>>) {
    fun all(name: String): List<String> = headers.filter { it.first.equals(name, ignoreCase = true) }.map { it.second }

    fun first(name: String): String? = all(name).firstOrNull()

    /** Whether a comma-separated header holds this word. */
    fun lists(name: String, word: String): Boolean =
        all(name).any { value -> value.split(',').any { it.trim().equals(word, ignoreCase = true) } }
}

internal class BadHead(val refusal: Refusal) : Exception()

/** Blocks; the caller closes the socket when it takes too long. */
internal fun readHead(input: InputStream): RequestHead {
    val text = StringBuilder()
    while (!text.endsWith(HEAD_END)) {
        if (text.length >= MAX_HEAD_BYTES) throw BadHead(Refusal.HEAD_TOO_LARGE)
        val byte = input.read()
        if (byte < 0) throw EOFException()
        text.append(byte.toChar())
    }
    val lines = text.removeSuffix(HEAD_END).split("\r\n")
    // Such as a bare line feed, which could hide a header from the gate that others would see.
    if (lines.any { line -> line.any { (it < ' ' && it != '\t') || it == '\u007f' } }) throw BadHead(Refusal.BAD_REQUEST)
    val request = lines.first().split(' ')
    if (request.size != 3 || request[2] != "HTTP/1.1") throw BadHead(Refusal.BAD_REQUEST)
    val headers = lines.drop(1).map { line ->
        val name = line.substringBefore(':', "")
        if (!HEADER_NAME.matches(name)) throw BadHead(Refusal.BAD_REQUEST)
        name to line.substringAfter(':').trim()
    }
    return RequestHead(request[0], request[1], headers)
}
