package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.store.DocChange
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class SyncLinkTest {
    private val fixture = ServerFixture()
    private val server = fixture.server
    private val headset = TestHeadset()

    @After
    fun stop() = fixture.close()

    private suspend fun synced(): TestLink {
        server.startPairing()
        val link = headset.pairByCode(fixture.port).link
        link.send("""{"type":"sync.manifest","docs":{}}""")
        link.expect("sync.manifest")
        link.expect("sync.done")
        link.send("""{"type":"sync.done","count":0}""")
        until { server.status.value.synced }
        return link
    }

    private fun ids(message: JsonObject) = message.items("docs").map { (it as JsonObject).text("id") }

    @Test
    fun editsTravelBothWays() = runBlocking {
        val link = synced()
        val body = DocumentCodec.write(Defaults.prefs().copy(curveRadius = 0.6))
        val t = fixture.clock.now()
        link.send(
            """{"type":"sync.docs","seq":1,"docs":[{"id":"prefs","rev":{"t":$t,"d":"${headset.deviceId}"},""" +
                """"deleted":false,"body":$body}]}""",
        )
        link.expect("sync.ack")
        assertEquals(headset.deviceId, fixture.documents.row("prefs")?.rev?.d)

        fixture.documents.commit(listOf(DocChange.Put("weather", Defaults.weather().copy(unit = "Fahrenheit"))))
        val sent = link.expect("sync.docs")
        assertEquals(listOf("weather"), ids(sent))
        assertEquals(PHONE_ID, (sent.items("docs").first() as JsonObject).obj("rev").text("d"))
        until { server.status.value.lastSyncMs != null }
        assertEquals(server.status.value.lastSyncMs, fixture.pairing.headset?.lastSyncMs)
    }

    @Test
    fun sensorsAndAlignFollowTheSubscription() = runBlocking {
        val link = synced()
        link.send("""{"type":"sensors.sub","groups":["battery"]}""")
        val data = link.expect("sensors.data")
        assertTrue("battery" in data && "location" !in data)
        assertTrue(server.align())
        link.expect("sensors.align")
        link.close()
    }

    @Test
    fun alignWithoutALinkSaysSo() = runBlocking {
        assertEquals(false, server.align())
    }
}
