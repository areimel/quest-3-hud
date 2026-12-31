package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flag
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.pair.Vectors.hex
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PairingTest {
    private val secret = ByteArray(16) { it.toByte() }
    private val id = "ph_8899aabbccddeeff"

    private fun parsed(uri: String) = PairUri.parse(uri) as PairUriResult.Ok

    @Test
    fun codeNormalisation() {
        for (case in Vectors.cases("codeNormalisation")) {
            assertEquals(case.text("typed"), case.textOrNull("expected"), TypedCode.normalise(case.text("typed")))
        }
    }

    @Test
    fun randomCodesAreValidAndShownInHalves() {
        repeat(50) {
            val code = TypedCode.random()
            assertEquals(code, TypedCode.normalise(code))
        }
        assertEquals("7K3M-9QXT", TypedCode.format("7K3M9QXT"))
    }

    @Test
    fun pairingUriVectors() {
        for (case in Vectors.cases("pairingUris") + Vectors.cases("phonePairingUris")) {
            val name = case.text("name")
            val expected = case.obj("expected")
            val got = PairUri.parse(case.text("uri"))
            if (!expected.flag("ok")) {
                assertEquals(name, PairUriResult.Failed(expected.text("reason")), got)
                continue
            }
            val value = expected.obj("value")
            val ok = got as PairUriResult.Ok
            assertEquals(name, value.items("addresses").map { it.jsonPrimitive.content }, ok.addresses)
            assertEquals(name, value.whole("port").toInt(), ok.port)
            assertEquals(name, value.text("pcId"), ok.deviceId)
            assertEquals(name, value.text("pcName"), ok.name)
            assertEquals(name, value.text("secretHex"), hex(ok.secret))
            assertEquals(name, value.textOrNull("kind") ?: "pc", ok.kind)
        }
    }

    @Test
    fun buildsTheVectorUris() {
        val uris = Vectors.cases("phonePairingUris").associate { it.text("name") to it.text("uri") }
        assertEquals(uris["a phone"], PairUri.build(listOf("192.168.43.1"), 47800, id, "Pixel 9", secret))
        val long = PairUri.build(listOf("192.168.100.200", "192.168.200.100"), 65535, id, "N".repeat(40), secret)
        assertEquals(uris["the longest allowed, 130 characters"], long)
    }

    @Test
    fun shortensTheNameByWholeCodePoints() {
        val name = "Caf\u00e9 + \ud83d\ude00".repeat(10) + "\ud800"
        val uri = PairUri.build(listOf("192.168.100.200", "192.168.200.100"), 65535, id, name, secret)
        assertTrue(uri.length <= Contract.PAIR_URI_MAX_LENGTH)
        val kept = parsed(uri).name
        assertTrue(kept.isNotEmpty() && name.startsWith(kept))
        assertTrue(!kept.last().isHighSurrogate())
    }

    @Test
    fun refusesBrokenNamesAndOffers() {
        val good = PairUri.build(listOf("192.168.43.1"), 47800, id, "", secret)
        for (name in listOf("%", "%4", "%zz", "%C3", "%ED%A0%80", "%C3x%A9")) {
            assertEquals(name, PairUriResult.Failed("invalid"), PairUri.parse("$good&n=$name"))
        }
        assertNull(runCatching { PairUri.build(listOf("8.8.8.8"), 47800, id, "", secret) }.getOrNull())
        assertNull(runCatching { PairUri.build(listOf("192.168.43.1"), 0, id, "", secret) }.getOrNull())
        assertNull(runCatching { PairUri.build(emptyList(), 47800, id, "", secret) }.getOrNull())
    }
}
