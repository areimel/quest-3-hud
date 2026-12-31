package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.RejectedDoc
import kotlinx.coroutines.CoroutineScope

data class SyncStatus(val live: Boolean, val lastSyncMs: Long?, val rejected: List<RejectedDoc>)

/** One authenticated link, from the manifest on. */
class SyncSession(
    documents: Documents,
    clock: LinkClock,
    feed: SensorFeed,
    scope: CoroutineScope,
    send: (LinkMessage) -> Unit,
    close: (code: Int) -> Unit,
    onStatus: (SyncStatus) -> Unit,
    onUnpair: () -> Unit,
    log: LinkLog,
) {
    fun start(): Unit = TODO("android-6")
    suspend fun receive(message: LinkMessage): Unit = TODO("android-6")
    fun dispose(): Unit = TODO("android-6")
}
