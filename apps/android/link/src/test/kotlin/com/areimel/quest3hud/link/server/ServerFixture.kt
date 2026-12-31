package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout

internal const val PHONE_ID = "ph_00112233445566ff"
internal const val CODE = "7K3M9QXT"

internal open class MemoryPairingStore : PairingStore {
    @Volatile
    var headset: PairedHeadset? = null
    override fun load() = headset
    override fun save(headset: PairedHeadset) {
        this.headset = headset
    }

    override fun clear() {
        headset = null
    }
}

/** A real server on 127.0.0.1 with a free port. */
internal class ServerFixture(
    port: Int = 0,
    maxConnections: Int = MAX_CONNECTIONS,
    peerAddress: (String) -> String = { it },
    listenHost: String = "127.0.0.1",
    addresses: List<String> = listOf("127.0.0.1"),
    val pairing: MemoryPairingStore = MemoryPairingStore(),
) {
    val clock = LinkClock(System::currentTimeMillis)
    val documents = Documents(MemoryDocStore(), PHONE_ID, clock::now).apply { seed() }
    val server = LinkServer(
        PhoneIdentity(PHONE_ID, { "Test phone" }, "test"), documents, pairing, ScriptedSensors(clock::ownNow), clock,
        { addresses }, OfferBook(System::currentTimeMillis, fixedCode = CODE), LinkLog.None,
        listenHost = listenHost, maxConnections = maxConnections, peerAddress = peerAddress,
    )
    val port: Int get() = server.status.value.port

    init {
        runBlocking { server.start(port) }
    }

    fun close() = runBlocking { server.stop() }
}

internal suspend fun until(condition: () -> Boolean) = withTimeout(10_000) {
    while (!condition()) delay(20)
}
