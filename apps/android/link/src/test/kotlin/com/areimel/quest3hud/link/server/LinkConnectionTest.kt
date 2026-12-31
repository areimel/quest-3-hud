package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.Handshake
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PhoneIdentity
import io.ktor.utils.io.ByteChannel
import io.ktor.utils.io.InternalAPI
import io.ktor.websocket.DefaultWebSocketSession
import io.ktor.websocket.RawWebSocket
import kotlinx.coroutines.job
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import org.junit.Assert.assertNotNull
import org.junit.Test

class LinkConnectionTest {
    @OptIn(InternalAPI::class)
    @Test
    fun nothingKeepsRunningAfterAStrangerHungUp() = runBlocking {
        val input = ByteChannel()
        val raw = RawWebSocket(input, ByteChannel(), coroutineContext = coroutineContext)
        val session = DefaultWebSocketSession(raw, pingIntervalMillis = 0).apply { start() }
        val connection = LinkConnection(session, {}, LinkLog.None)
        input.flushAndClose()
        val handshake = Handshake(
            PhoneIdentity(PHONE_ID, { "Test phone" }, "test"), OfferBook(System::currentTimeMillis), { null },
            addresses = { emptyList() }, port = { 1 }, nonce = { ByteArray(32) },
        )
        connection.serve(handshake, { _, _ -> null }, greeted = {}) {}
        // The connection's sender is a child of this job.
        assertNotNull(withTimeoutOrNull(2000) { session.coroutineContext.job.join() })
    }
}
