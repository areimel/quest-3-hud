// What every HTTP request goes through before routing: who may ask (protocol 2) and what there is to ask for.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.pair.LocalNetwork
import io.ktor.http.ContentType
import io.ktor.http.HttpHeaders
import io.ktor.http.HttpStatusCode
import io.ktor.server.application.Application
import io.ktor.server.application.ApplicationCall
import io.ktor.server.application.ApplicationCallPipeline
import io.ktor.server.application.call
import io.ktor.server.request.httpMethod
import io.ktor.server.request.uri
import io.ktor.server.response.header
import io.ktor.server.response.respondText
import io.ktor.util.AttributeKey
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

/** Protocol 4.1. */
private const val MAX_UNAUTHENTICATED = 8

/** The TypeScript server's `MAX_CONNECTIONS` (core/src/link/listener.ts). */
internal const val MAX_CONNECTIONS = 64

/** One of the places for connections that have not proved who they are. Releasing twice is harmless. */
internal class Slot(private val taken: AtomicInteger) {
    private val released = AtomicBoolean()

    fun release() {
        if (released.compareAndSet(false, true)) taken.decrementAndGet()
    }
}

internal val SLOT = AttributeKey<Slot>("q3hud-slot")

/** Only an upgrade of `GET /link` from a local peer, while there is a place for it, gets through to routing. */
internal fun Application.gate(unauthenticated: AtomicInteger, maxConnections: Int, peerAddress: (String) -> String) {
    // A connection is counted while a request of it is served, so a WebSocket for as long as it is open.
    val open = AtomicInteger()
    intercept(ApplicationCallPipeline.Plugins) {
        try {
            if (open.incrementAndGet() > maxConnections) {
                call.response.header(HttpHeaders.Connection, "close")
                call.refuse(HttpStatusCode.ServiceUnavailable, "busy", "Too many connections are open.")
                finish()
            } else {
                proceed()
            }
        } finally {
            open.decrementAndGet()
        }
    }
    intercept(ApplicationCallPipeline.Plugins) {
        val request = call.request
        val headers = request.headers
        if (!LocalNetwork.isLocalAddress(peerAddress(request.local.remoteAddress))) {
            call.response.header(HttpHeaders.Connection, "close")
            call.refuse(HttpStatusCode.Forbidden, "forbidden", "This request is not allowed.")
        } else if (headers[HttpHeaders.Origin] != null || !LocalNetwork.isAllowedHostHeader(headers[HttpHeaders.Host])) {
            call.refuse(HttpStatusCode.Forbidden, "forbidden", "This request is not allowed.")
        } else if (request.uri != Contract.LINK_PATH) {
            call.refuse(HttpStatusCode.NotFound, "not-found", "There is nothing here.")
        } else if (request.httpMethod.value != "GET") {
            call.response.header(HttpHeaders.Allow, "GET")
            call.refuse(HttpStatusCode.MethodNotAllowed, "method-not-allowed", "That method is not allowed here.")
        } else if (!headers[HttpHeaders.Upgrade].equals("websocket", ignoreCase = true)) {
            call.refuse(HttpStatusCode.UpgradeRequired, "upgrade-required", "This address is a WebSocket.")
        } else if (unauthenticated.incrementAndGet() > MAX_UNAUTHENTICATED) {
            unauthenticated.decrementAndGet()
            call.response.header(HttpHeaders.Connection, "close")
            call.refuse(HttpStatusCode.ServiceUnavailable, "busy", "Too many connections are waiting.")
        } else {
            val slot = Slot(unauthenticated)
            call.attributes.put(SLOT, slot)
            try {
                proceed()
            } finally {
                slot.release()
            }
            return@intercept
        }
        finish()
    }
}

private suspend fun ApplicationCall.refuse(status: HttpStatusCode, type: String, message: String) {
    val body = buildJsonObject {
        putJsonObject("error") {
            put("message", message)
            put("type", type)
        }
    }
    respondText(body.toString(), ContentType.Application.Json, status)
}
