package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.concurrent.Executors

class OfferBookTest {
    private var time = 1000L
    private val book = OfferBook({ time }, fixedCode = "7k3m-9qxt")

    @Test
    fun anOfferLivesFiveMinutes() {
        assertNull(book.current())
        assertTrue(book.codeLocked())
        val offer = book.create()
        assertEquals("7K3M9QXT", offer.code)
        assertEquals(time + Contract.OFFER_LIFETIME_MS, offer.expiresAtMs)
        time = offer.expiresAtMs - 1
        assertSame(offer, book.current())
        time++
        assertNull(book.current())
        assertNull(book.use())
    }

    @Test
    fun aNewOfferReplacesTheOldAndCancelEndsIt() {
        val first = book.create()
        val second = book.create()
        assertNotEquals(first.secret.toList(), second.secret.toList())
        assertSame(second, book.current())
        book.cancel()
        assertNull(book.current())
    }

    @Test
    fun threeWrongCodesLock() {
        book.create()
        assertEquals(listOf(2, 1, 0, 0), List(4) { book.wrongCode() })
        assertTrue(book.codeLocked())
    }

    @Test
    fun onlyOneCallerUsesAnOffer() {
        val offer = book.create()
        val pool = Executors.newFixedThreadPool(8)
        try {
            val results = pool.invokeAll(List(32) { java.util.concurrent.Callable { book.use() } }).map { it.get() }
            assertEquals(listOf(offer), results.filterNotNull())
            assertNotNull(offer)
        } finally {
            pool.shutdown()
        }
    }

    @Test(expected = IllegalArgumentException::class)
    fun aBadFixedCodeIsRefused() {
        OfferBook({ 0 }, fixedCode = "short")
    }
}
