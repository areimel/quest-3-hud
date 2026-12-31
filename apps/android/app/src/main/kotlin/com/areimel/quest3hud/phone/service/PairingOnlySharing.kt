package com.areimel.quest3hud.phone.service

/** What the switch should do after a look at an offer. */
enum class PairingEnd { NOTHING, SAVE_ON, TURN_OFF }

/**
 * Whether sharing is on only so that a headset can pair (protocol 3.1). Such sharing is not saved as on,
 * and stops when the offer is cancelled or runs out with nothing paired.
 *
 * A used offer closes a moment before the pairing is stored, so a closed offer alone ends nothing:
 * only the deadline or the owner's cancel does.
 *
 * @param now the monotonic clock the offer's expiry is on
 */
internal class PairingOnlySharing(private val now: () -> Long) {
    var only = false
        private set
    private var expiresAtMs = Long.MAX_VALUE

    /** A code was asked for. `sharingWanted`: the owner has the switch on. */
    fun asked(sharingWanted: Boolean, paired: Boolean) {
        only = !sharingWanted && !paired
        expiresAtMs = Long.MAX_VALUE
    }

    fun offered(expiresAtMs: Long) {
        this.expiresAtMs = expiresAtMs
    }

    /** The owner switched sharing on or off, or it stopped. */
    fun clear() {
        only = false
    }

    fun look(paired: Boolean): PairingEnd = when {
        !only -> PairingEnd.NOTHING
        paired -> PairingEnd.SAVE_ON
        now() >= expiresAtMs -> PairingEnd.TURN_OFF
        else -> PairingEnd.NOTHING
    }

    fun cancelled(paired: Boolean): PairingEnd = when {
        !only -> PairingEnd.NOTHING
        paired -> PairingEnd.SAVE_ON
        else -> PairingEnd.TURN_OFF
    }
}
