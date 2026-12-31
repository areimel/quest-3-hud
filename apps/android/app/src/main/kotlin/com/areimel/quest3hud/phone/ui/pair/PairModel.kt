package com.areimel.quest3hud.phone.ui.pair

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.phone.NetworkState

/** What the Pair screen shows. `toString` of the offer state would carry the code, so it is no data class. */
sealed interface PairUi {
    data class Unpaired(val noAddress: Boolean, val problem: String?) : PairUi

    class Offering(
        /** Null unless it names the addresses the phone has now. */
        val qr: String?,
        /** Null once three wrong tries have locked it. */
        val code: String?,
        /** The phone's addresses now, best first; the headset is typed one of them. */
        val addresses: List<String>,
        val port: Int,
        val timeLeft: String,
        /** The network changed, or turned up, after the code was made. */
        val newCodeForQr: Boolean,
        val problem: String?,
    ) : PairUi

    data class Paired(val name: String, val connected: Boolean) : PairUi
}

/** An open offer wins over an earlier pairing. `nowMs` is the monotonic clock, as the offer's expiry is. */
fun pairUi(link: LinkStatus, offer: PairingOffer?, network: NetworkState, nowMs: Long): PairUi {
    // The server reports an expiry a little late; a code that has run out is not shown meanwhile.
    if (offer != null && nowMs < offer.expiresAtMs) {
        val addresses = network.addresses.take(Contract.MAX_PC_ADDRESSES_IN_QR)
        val named = offer.uri.isNotEmpty() && offer.addresses.toSet() == addresses.toSet()
        return PairUi.Offering(
            qr = offer.uri.takeIf { named },
            code = offer.code.takeUnless { link.codeLocked },
            addresses = addresses,
            port = link.port,
            timeLeft = timeLeft(offer.expiresAtMs - nowMs),
            newCodeForQr = !named && addresses.isNotEmpty(),
            problem = link.problem,
        )
    }
    val name = link.headsetName
    return if (name != null) {
        PairUi.Paired(name, link.connected)
    } else {
        PairUi.Unpaired(network.addresses.isEmpty(), link.problem)
    }
}

/** Minutes and seconds, rounded up, never below zero. */
fun timeLeft(ms: Long): String {
    val seconds = (ms.coerceAtLeast(0) + 999) / 1000
    return "${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}"
}
