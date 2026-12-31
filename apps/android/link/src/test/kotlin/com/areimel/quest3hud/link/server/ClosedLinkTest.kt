package com.areimel.quest3hud.link.server

import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test

/** A link the phone closes is over, whatever the other side does with its socket. */
class ClosedLinkTest {
    private val fixture = ServerFixture()
    private val server = fixture.server
    private val links = mutableListOf<RawLink>()

    @After
    fun stop() {
        links.forEach { it.close() }
        fixture.close()
    }

    private suspend fun paired(): RawLink {
        server.startPairing()
        return TestHeadset().pairByCodeRaw(fixture.port).also(links::add)
    }

    @Test
    fun aBadMessageEndsTheLinkAtOnce() = runBlocking {
        val link = paired()
        assertEquals(true, server.status.value.connected)
        link.send("nonsense")
        link.expect("error")
        until { !server.status.value.connected }
        link.awaitDropped()
    }

    /** Takes the 45 s of the silence rule. */
    @Test
    fun aSilentHeadsetIsDroppedAfterThePingTimeout() = runBlocking {
        val link = paired()
        assertEquals("timeout", (link.expect("error")["code"].toString()).trim('"'))
        until { !server.status.value.connected }
        link.awaitDropped()
        assertFalse(server.status.value.connected)
    }

    @Test
    fun refusedSocketsThatStayOpenFreeTheirPlaces() = runBlocking {
        repeat(MAX_CONNECTIONS) {
            val link = RawLink(fixture.port).also(links::add)
            assertEquals(101, link.status)
            link.send("nonsense")
            link.expect("error")
        }
        until { RawLink(fixture.port).also(links::add).status == 101 }
    }
}
