package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.wire.RejectedDoc
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class StatusModelTest {
    private fun state(on: Boolean, name: String?, connected: Boolean = false, synced: Boolean = false) =
        linkUi(on, linkStatus(name, connected, synced), NetworkKind.HOTSPOT, 0).state.id

    @Test
    fun saysTheStateInWords() {
        assertEquals(R.string.status_off, state(false, "Quest"))
        assertEquals(R.string.status_not_paired, state(true, null))
        assertEquals(R.string.status_waiting, state(true, "Quest"))
        assertEquals(R.string.status_syncing, state(true, "Quest", connected = true))
        assertEquals(R.string.status_synced, state(true, "Quest", connected = true, synced = true))
    }

    @Test
    fun countsTheTimeSinceTheLastSync() {
        fun at(ago: Long) =
            linkUi(true, linkStatus("Q", lastSyncMs = 1000), NetworkKind.HOTSPOT, 1000 + ago).lastSync
        assertEquals(UiText(R.string.status_last_sync_now), at(-5))
        assertEquals(UiText(R.string.status_last_sync_minutes, 2L), at(150_000))
        assertEquals(UiText(R.string.status_last_sync_hours, 3L), at(3 * 3_600_000L))
        assertEquals(UiText(R.string.status_last_sync_days, 2L), at(48 * 3_600_000L))
        assertNull(linkUi(true, linkStatus("Q"), NetworkKind.HOTSPOT, 0).lastSync)
    }

    @Test
    fun warnsOnlyWhileSharingOnWifi() {
        assertTrue(linkUi(true, linkStatus(), NetworkKind.WIFI, 0).wifiWarning)
        assertFalse(linkUi(false, linkStatus(), NetworkKind.WIFI, 0).wifiWarning)
        assertFalse(linkUi(true, linkStatus(), NetworkKind.HOTSPOT, 0).wifiWarning)
    }

    @Test
    fun alignsOnlyWhenConnected() {
        assertTrue(linkUi(true, linkStatus("Q", connected = true), NetworkKind.WIFI, 0).alignEnabled)
        assertFalse(linkUi(true, linkStatus("Q"), NetworkKind.WIFI, 0).alignEnabled)
    }

    @Test
    fun listsRefusedDocumentsByIdAndReason() {
        val link = linkStatus("Q").copy(rejected = listOf(RejectedDoc("notes:a", Revision(1, "d"), "too_big", "")))
        assertEquals(
            listOf(UiText(R.string.status_rejected_item, "notes:a", "too_big")),
            linkUi(true, link, NetworkKind.WIFI, 0).refused,
        )
    }
}
