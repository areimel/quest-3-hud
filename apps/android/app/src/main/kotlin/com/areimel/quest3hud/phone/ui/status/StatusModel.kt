package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.R

/** What the top of the Status screen says about the link. */
data class LinkUi(
    val state: UiText,
    val lastSync: UiText?,
    val problem: String?,
    val refused: List<UiText>,
    val wifiWarning: Boolean,
    val alignEnabled: Boolean,
)

fun linkUi(on: Boolean, link: LinkStatus, network: NetworkKind, linkNowMs: Long): LinkUi {
    val name = link.headsetName
    val state = when {
        !on -> UiText(R.string.status_off)
        name == null -> UiText(R.string.status_not_paired)
        !link.connected -> UiText(R.string.status_waiting, name)
        !link.synced -> UiText(R.string.status_syncing, name)
        else -> UiText(R.string.status_synced, name)
    }
    return LinkUi(
        state = state,
        lastSync = link.lastSyncMs?.let { ago(linkNowMs - it) },
        problem = link.problem.takeIf { on },
        refused = link.rejected.map { UiText(R.string.status_rejected_item, it.id, it.message.ifBlank { it.code }) },
        wifiWarning = on && network == NetworkKind.WIFI,
        alignEnabled = on && link.connected,
    )
}

private const val MINUTE_MS = 60_000L
private const val HOUR_MS = 60 * MINUTE_MS
private const val DAY_MS = 24 * HOUR_MS

private fun ago(ms: Long): UiText = when {
    ms < MINUTE_MS -> UiText(R.string.status_last_sync_now)
    ms < HOUR_MS -> UiText(R.string.status_last_sync_minutes, ms / MINUTE_MS)
    ms < DAY_MS -> UiText(R.string.status_last_sync_hours, ms / HOUR_MS)
    else -> UiText(R.string.status_last_sync_days, ms / DAY_MS)
}
