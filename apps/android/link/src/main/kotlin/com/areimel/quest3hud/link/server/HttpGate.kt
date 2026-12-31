// Who may ask (protocol 2), what there is to ask for, and the few answers in HTTP.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.pair.LocalNetwork
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject
import java.security.MessageDigest
import java.util.Base64

/** RFC 6455 section 1.3. */
private const val ACCEPT_SUFFIX = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"

private const val KEY_BYTES = 16

internal class Refusal(
    private val status: String,
    private val type: String,
    private val message: String,
    private val header: String? = null,
) {
    fun toBytes(): ByteArray {
        val body = buildJsonObject {
            putJsonObject("error") {
                put("message", message)
                put("type", type)
            }
        }.toString().toByteArray()
        val head = listOfNotNull(
            "HTTP/1.1 $status", "Content-Type: application/json", "Content-Length: ${body.size}",
            "Connection: close", header,
        )
        return head.joinToString("\r\n", postfix = "\r\n\r\n").toByteArray() + body
    }

    companion object {
        val FORBIDDEN = Refusal("403 Forbidden", "forbidden", "This request is not allowed.")
        val NOT_FOUND = Refusal("404 Not Found", "not-found", "There is nothing here.")
        val BAD_METHOD =
            Refusal("405 Method Not Allowed", "method-not-allowed", "That method is not allowed here.", "Allow: GET")
        val BAD_REQUEST = Refusal("400 Bad Request", "bad-request", "The request is not valid.")
        val HEAD_TOO_LARGE =
            Refusal("431 Request Header Fields Too Large", "too-large", "The request is too large.")
        val NOT_WEBSOCKET = Refusal(
            "426 Upgrade Required", "upgrade-required", "This address is a WebSocket.",
            "Upgrade: websocket\r\nSec-WebSocket-Version: 13",
        )
        val FULL = Refusal("503 Service Unavailable", "busy", "Too many connections are open.")
        val TOO_MANY_WAITING = Refusal("503 Service Unavailable", "busy", "Too many connections are waiting.")
    }
}

/** Null for a proper upgrade of `GET /link`. */
internal fun RequestHead.refusal(): Refusal? = when {
    all("Host").size > 1 -> Refusal.BAD_REQUEST
    first("Origin") != null || !LocalNetwork.isAllowedHostHeader(first("Host")) -> Refusal.FORBIDDEN
    target != Contract.LINK_PATH -> Refusal.NOT_FOUND
    method != "GET" -> Refusal.BAD_METHOD
    first("Transfer-Encoding") != null || all("Content-Length").any { it != "0" } -> Refusal.BAD_REQUEST
    !lists("Upgrade", "websocket") || !lists("Connection", "upgrade") -> Refusal.NOT_WEBSOCKET
    all("Sec-WebSocket-Version").size > 1 -> Refusal.BAD_REQUEST
    first("Sec-WebSocket-Version") != "13" -> Refusal.NOT_WEBSOCKET
    all("Sec-WebSocket-Key").singleOrNull()?.let(::isKey) != true -> Refusal.BAD_REQUEST
    else -> null
}

private fun isKey(text: String): Boolean = try {
    Base64.getDecoder().decode(text).size == KEY_BYTES
} catch (e: IllegalArgumentException) {
    false
}

/** The answer to a request that [refusal] lets through. */
internal fun RequestHead.switchToWebSocket(): ByteArray {
    val key = first("Sec-WebSocket-Key") + ACCEPT_SUFFIX
    val accept = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-1").digest(key.toByteArray()))
    return ("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
        "Sec-WebSocket-Accept: $accept\r\n\r\n").toByteArray()
}
