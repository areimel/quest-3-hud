package com.areimel.quest3hud.phone.service

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Protocol 3.1: sharing switched on only to pair stops again when nothing pairs. */
class PairingOnlySharingTest {
    private var now = 1000L
    private val pairing = PairingOnlySharing { now }

    private fun askedWhileOff() {
        pairing.asked(sharingWanted = false, paired = false)
        pairing.offered(expiresAtMs = 2000)
    }

    @Test
    fun cancellingTurnsItOff() {
        askedWhileOff()
        assertTrue(pairing.only)
        assertEquals(PairingEnd.TURN_OFF, pairing.cancelled(paired = false))
    }

    @Test
    fun expiryTurnsItOff() {
        askedWhileOff()
        assertEquals(PairingEnd.NOTHING, pairing.look(paired = false))
        now = 2000
        assertEquals(PairingEnd.TURN_OFF, pairing.look(paired = false))
    }

    @Test
    fun aUsedCodeKeepsItOnAlsoBeforeThePairingIsSaved() {
        askedWhileOff()
        now = 1500
        // The offer is taken a moment before the headset's pairing is stored.
        assertEquals(PairingEnd.NOTHING, pairing.look(paired = false))
        assertEquals(PairingEnd.SAVE_ON, pairing.look(paired = true))
    }

    @Test
    fun theOwnersOwnSwitchIsLeftAlone() {
        pairing.asked(sharingWanted = true, paired = false)
        pairing.offered(expiresAtMs = 2000)
        assertFalse(pairing.only)
        assertEquals(PairingEnd.NOTHING, pairing.cancelled(paired = false))
        now = 3000
        assertEquals(PairingEnd.NOTHING, pairing.look(paired = false))
    }

    @Test
    fun switchingByHandEndsTheHold() {
        askedWhileOff()
        pairing.clear()
        assertFalse(pairing.only)
        assertEquals(PairingEnd.NOTHING, pairing.cancelled(paired = false))
    }

    @Test
    fun aSecondAskDoesNotKeepTheFirstDeadline() {
        askedWhileOff()
        now = 2500
        pairing.asked(sharingWanted = false, paired = false)
        assertEquals(PairingEnd.NOTHING, pairing.look(paired = false))
    }
}
