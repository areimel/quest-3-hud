package com.areimel.quest3hud.phone.ui.pair

import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.NetworkState
import com.areimel.quest3hud.phone.ui.status.linkStatus
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PairModelTest {
    private val hotspot = NetworkState(NetworkKind.HOTSPOT, listOf("192.168.43.1", "10.0.0.2"))
    private val offline = NetworkState(NetworkKind.NONE, emptyList())

    private val wifi = NetworkState(NetworkKind.WIFI, listOf("192.168.1.20"), onWifi = true)

    private fun offer(uri: String, addresses: List<String> = hotspot.addresses) =
        PairingOffer(uri, "ABCD-EFGH", 61_000, if (uri.isEmpty()) emptyList() else addresses)

    private fun offering(uri: String, network: NetworkState) =
        pairUi(linkStatus("Old"), offer(uri), network, 0) as PairUi.Offering

    @Test
    fun showsNoOfferStates() {
        assertEquals(PairUi.Unpaired(false, null), pairUi(linkStatus(), null, hotspot, 0))
        assertEquals(PairUi.Unpaired(true, "busy"), pairUi(linkStatus(problem = "busy"), null, offline, 0))
        assertEquals(PairUi.Paired("Quest", true), pairUi(linkStatus("Quest", true), null, offline, 0))
    }

    @Test
    fun showsAnOpenOfferOverAnEarlierPairing() {
        val ui = offering("questhud://x", hotspot)
        assertEquals("questhud://x", ui.qr)
        assertEquals(listOf("192.168.43.1", "10.0.0.2"), ui.addresses)
        assertEquals("1:01", ui.timeLeft)
        assertFalse(ui.newCodeForQr)
    }

    @Test
    fun hasNoQrCodeWithoutAnAddress() {
        assertNull(offering("", offline).qr)
        assertNull(offering("questhud://x", offline).qr)
        val later = offering("", hotspot)
        assertNull(later.qr)
        assertTrue(later.newCodeForQr)
    }

    @Test
    fun hidesAQrCodeThatNamesAnotherNetwork() {
        val changed = offering("questhud://x", wifi)
        assertNull(changed.qr)
        assertTrue(changed.newCodeForQr)
        assertEquals(listOf("192.168.1.20"), changed.addresses)
        // A network added beside the first is one the QR code does not name either.
        val added = pairUi(linkStatus(), offer("questhud://x", wifi.addresses), hotspot, 0) as PairUi.Offering
        assertNull(added.qr)
        // Back on the network it was made on, it is good again.
        assertEquals("questhud://x", offering("questhud://x", hotspot).qr)
    }

    @Test
    fun dropsALockedTypedCodeButKeepsTheQrCode() {
        val locked = linkStatus().copy(offerOpen = true, codeLocked = true)
        val ui = pairUi(locked, offer("questhud://x"), hotspot, 0) as PairUi.Offering
        assertNull(ui.code)
        assertEquals("questhud://x", ui.qr)
    }

    @Test
    fun showsNoCodeOnceItHasRunOut() {
        assertEquals(PairUi.Unpaired(false, null), pairUi(linkStatus(), offer("questhud://x"), hotspot, 61_000))
    }

    @Test
    fun countsDownToZero() {
        assertEquals("5:00", timeLeft(300_000))
        assertEquals("0:01", timeLeft(1))
        assertEquals("0:00", timeLeft(-5000))
    }

    @Test
    fun drawsTheQrCodeWithItsQuietZoneInWholePixels() {
        val matrix = QrMatrix.of("questhud://pair?x=1")
        for (i in 0 until matrix.size) {
            for (edge in 0 until QUIET_ZONE_MODULES) {
                assertFalse(matrix.isDark(i, edge))
                assertFalse(matrix.isDark(edge, i))
                assertFalse(matrix.isDark(i, matrix.size - 1 - edge))
            }
        }
        assertTrue(matrix.isDark(QUIET_ZONE_MODULES, QUIET_ZONE_MODULES))
        assertEquals(21 + 2 * QUIET_ZONE_MODULES, QrMatrix.of("a").size)
        assertEquals(34, modulePixels(1000f, 29))
    }
}
