package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.wire.LinkError
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.Welcome

class PhoneIdentity(val deviceId: String, val name: () -> String, val appVersion: String)

class Peer(val mode: String, val deviceId: String, val deviceName: String, val deviceSecret: ByteArray)

sealed interface Step {
    data class Continue(val send: LinkMessage) : Step
    class Accept(val send: Welcome, val peer: Peer) : Step
    data class Refuse(val send: LinkError, val closeCode: Int, val delayMs: Long) : Step
}

/** The phone's half of protocol section 4, for one connection. */
class Handshake(
    me: PhoneIdentity,
    offers: OfferBook,
    secretOf: (deviceId: String) -> ByteArray?,
    addresses: () -> List<String>,
    port: () -> Int,
    nonce: () -> ByteArray,
) {
    val timeoutMs: Long get() = TODO("android-2")
    fun receive(text: String): Step = TODO("android-2")
    fun timedOut(): Step = TODO("android-2")
}

/** The error message and close code of an error code. */
fun linkError(code: String): Pair<LinkError, Int> = TODO("android-2")
