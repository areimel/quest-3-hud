package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.pair.PairUri
import com.areimel.quest3hud.link.pair.PairUriResult
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PairingLinkTest {
    private val fixture = ServerFixture()
    private val server = fixture.server
    private val headset = TestHeadset()

    @After
    fun stop() = fixture.close()

    @Test
    fun pairsByTypedCodeThenResumes() = runBlocking {
        val offer = server.startPairing()
        assertEquals("7K3M-9QXT", offer.code)
        assertTrue(server.status.value.offerOpen)
        val first = headset.pairByCode(fixture.port)
        assertTrue(first.welcomed)
        assertEquals("Test headset", fixture.pairing.headset?.name)
        until { server.status.value.run { connected && !offerOpen && headsetName == "Test headset" } }
        first.link.close()
        until { !server.status.value.connected }

        assertTrue(headset.resume(fixture.port).welcomed)
        until { server.status.value.connected }
    }

    @Test
    fun pairsByQrSecret() = runBlocking {
        val uri = PairUri.parse(server.startPairing().uri) as PairUriResult.Ok
        assertEquals(fixture.port, uri.port)
        assertTrue(headset.pairBySecret(fixture.port, uri.secret).welcomed)
    }

    @Test
    fun threeWrongCodesLockTheCode() = runBlocking {
        server.startPairing()
        repeat(3) {
            val refused = headset.pairByCode(fixture.port, "00000000")
            assertEquals("bad-proof", refused.errorCode)
            assertEquals(2L - it, refused.reply.whole("attemptsLeft"))
            assertEquals(4401, refused.link.closeCode())
        }
        assertEquals("code-locked", headset.pairByCode(fixture.port).errorCode)
        assertNull(fixture.pairing.headset)
    }

    @Test
    fun theStatusSaysWhenTheCodeIsLocked() = runBlocking {
        assertFalse(server.status.value.codeLocked) // no offer, so nothing to lock
        server.startPairing()
        repeat(2) { headset.pairByCode(fixture.port, "00000000") }
        assertFalse(server.status.value.codeLocked)
        headset.pairByCode(fixture.port, "00000000")
        until { server.status.value.codeLocked }
        assertTrue(server.status.value.offerOpen) // the QR code still works
        server.startPairing()
        assertFalse(server.status.value.codeLocked)
    }

    @Test
    fun theOfferSaysWhichAddressesItsQrCodeHolds() = runBlocking {
        val offer = server.startPairing()
        assertEquals((PairUri.parse(offer.uri) as PairUriResult.Ok).addresses, offer.addresses)
        assertEquals(listOf("127.0.0.1"), offer.addresses)
    }

    @Test
    fun aNewLinkReplacesTheOld() = runBlocking {
        server.startPairing()
        val first = headset.pairByCode(fixture.port)
        val second = headset.resume(fixture.port)
        assertTrue(second.welcomed)
        assertEquals(4409, first.link.closeCode())
        until { server.status.value.connected }
    }

    @Test
    fun pairingAnotherHeadsetUnpairsTheFirst() = runBlocking {
        server.startPairing()
        val first = headset.pairByCode(fixture.port)
        server.startPairing()
        val other = TestHeadset("hs_fedcba9876543210")
        assertTrue(other.pairByCode(fixture.port).welcomed)
        first.link.expect("unpair")
        assertEquals(4410, first.link.closeCode())
        assertEquals("unknown-device", headset.resume(fixture.port).errorCode)
    }

    @Test
    fun forgetWhileConnected() = runBlocking {
        server.startPairing()
        val link = headset.pairByCode(fixture.port).link
        server.forget()
        assertNull(fixture.pairing.headset)
        link.expect("unpair")
        assertEquals(4410, link.closeCode())
        until { server.status.value.run { !connected && headsetName == null } }
    }

    @Test
    fun forgetWhileNotConnected() = runBlocking {
        server.startPairing()
        headset.pairByCode(fixture.port).link.close()
        until { !server.status.value.connected }
        server.forget()
        assertNull(server.status.value.headsetName)
        assertEquals("unknown-device", headset.resume(fixture.port).errorCode)
    }

    @Test
    fun forgettingKeepsLinkTimeUntilTheNextPairing() = runBlocking {
        server.startPairing()
        val link = headset.pairByCode(fixture.port).link
        link.send("""{"type":"ping","sentMs":5,"linkMs":${System.currentTimeMillis() + 60_000}}""")
        link.expect("pong")
        val offset = fixture.clock.offsetMs
        assertTrue(offset > 50_000)
        server.forget()
        assertEquals(offset, fixture.clock.offsetMs)

        server.startPairing()
        headset.pairByCode(fixture.port)
        assertEquals(0L, fixture.clock.offsetMs)
    }

    @Test
    fun anUnpairFromTheHeadsetForgetsIt() = runBlocking {
        server.startPairing()
        val link = headset.pairByCode(fixture.port).link
        link.send("""{"type":"unpair"}""")
        assertEquals(4410, link.closeCode())
        until { fixture.pairing.headset == null }
    }

    @Test
    fun aLargeMessageBeforeWelcomeIsRefused() = runBlocking {
        val tooLong = openLink(fixture.port)
        tooLong.send("""{"type":"hello","x":"${"a".repeat(5000)}"}""")
        assertEquals("too-large", tooLong.expect("error")["code"].toString().trim('"'))
        assertEquals(4413, tooLong.closeCode())

        val frame = openLink(fixture.port)
        frame.send("a".repeat(20_000))
        assertEquals(1009, frame.closeCode())
    }

    @Test
    fun aBinaryFrameIsABadMessage() = runBlocking {
        val link = openLink(fixture.port)
        link.sendBinary()
        assertEquals(4400, link.closeCode())
    }

    @Test
    fun afterWelcomeTheLimitIsAMebibyte() = runBlocking {
        server.startPairing()
        val link = headset.pairByCode(fixture.port).link
        // Over the pre-welcome frame size, and fine now.
        link.send("""{"type":"not-a-type","x":"${"a".repeat(100_000)}"}""")
        link.send("""{"type":"ping","sentMs":5}""")
        assertEquals(5L, link.expect("pong").whole("sentMs"))
        link.send("""{"type":"ping","sentMs":6,"x":"${"a".repeat(1_100_000)}"}""")
        assertEquals(4413, link.closeCode())
    }
}
