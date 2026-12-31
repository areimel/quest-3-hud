package com.areimel.quest3hud.link.actions

import com.sun.net.httpserver.HttpServer
import org.junit.Assert.assertEquals
import org.junit.Test
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.URL

class PlacesRequestTest {
    /** The default client name carries the phone's OS version, model and build. */
    @Test fun namesItselfWithAFixedClientName() {
        var agents: List<String>? = null
        val server = HttpServer.create(InetSocketAddress(InetAddress.getLoopbackAddress(), 0), 0)
        server.createContext("/") {
            agents = it.requestHeaders["User-Agent"]
            it.sendResponseHeaders(200, -1)
            it.close()
        }
        server.start()
        try {
            get(URL("http", server.address.hostString, server.address.port, "/"))
        } finally {
            server.stop(0)
        }
        assertEquals(listOf("Quest3Hud"), agents)
    }
}
