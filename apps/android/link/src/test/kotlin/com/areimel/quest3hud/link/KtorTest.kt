package com.areimel.quest3hud.link

import io.ktor.client.HttpClient
import io.ktor.client.plugins.websocket.WebSockets as ClientWebSockets
import io.ktor.client.plugins.websocket.webSocket
import io.ktor.server.application.install
import io.ktor.server.cio.CIO
import io.ktor.server.engine.embeddedServer
import io.ktor.server.routing.routing
import io.ktor.server.websocket.WebSockets
import io.ktor.server.websocket.webSocket
import io.ktor.websocket.Frame
import io.ktor.websocket.readText
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test
import io.ktor.client.engine.cio.CIO as ClientCIO

/** The libraries the server and its tests use resolve and work together. */
class KtorTest {
    @Test
    fun aWebSocketRoundTrips() = runTest {
        val server = embeddedServer(CIO, port = 0, host = "127.0.0.1") {
            install(WebSockets)
            routing { webSocket("/link") { send(Frame.Text("hello")) } }
        }
        server.startSuspend(wait = false)
        val client = HttpClient(ClientCIO) { install(ClientWebSockets) }
        try {
            val port = server.engine.resolvedConnectors().first().port
            client.webSocket("ws://127.0.0.1:$port/link") {
                assertEquals("hello", (incoming.receive() as Frame.Text).readText())
            }
        } finally {
            client.close()
            server.stopSuspend()
        }
    }
}
