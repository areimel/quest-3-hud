package com.areimel.quest3hud.phone.ui.pair

import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.phone.NetworkState

/** What the Pair screen shows. `toString` of the offer state would carry the code, so it is no data class. */
sealed interface PairUi {
    data class Unpaired(val noAddress: Boolean, val problem: String?) : PairUi

    class Offering(
        /** Null when there is no address a QR code could name. */
        val qr: String?,
        val code: String,
        val address: String?,
        val port: Int,
        val timeLeft: String,
        /** An address turned up after the code was made without one. */
        val newCodeForQr: Boolean,
        val problem: String?,
    ) : PairUi

    data class Paired(val name: String, val connected: Boolean) : PairUi
}

/** An open offer wins over an earlier pairing. `nowMs` is the phone's own clock, as the offer's expiry is. */
fun pairUi(link: LinkStatus, offer: PairingOffer?, network: NetworkState, nowMs: Long): PairUi {
    val address = network.addresses.firstOrNull()
    if (offer != null) {
        return PairUi.Offering(
            qr = offer.uri.takeIf { it.isNotEmpty() && address != null },
            code = offer.code,
            address = address,
            port = link.port,
            timeLeft = timeLeft(offer.expiresAtMs - nowMs),
            newCodeForQr = offer.uri.isEmpty() && address != null,
            problem = link.problem,
        )
    }
    val name = link.headsetName
    return if (name != null) {
        PairUi.Paired(name, link.connected)
    } else {
        PairUi.Unpaired(address == null, link.problem)
    }
}

/** Minutes and seconds, rounded up, never below zero. */
fun timeLeft(ms: Long): String {
    val seconds = (ms.coerceAtLeast(0) + 999) / 1000
    return "${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}"
}
