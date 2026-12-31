package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.RejectedDoc
import kotlinx.coroutines.flow.StateFlow

class PairedHeadset(val deviceId: String, val name: String, val secret: ByteArray, val lastSyncMs: Long?)

interface PairingStore {
    fun load(): PairedHeadset?
    fun save(headset: PairedHeadset)
    fun clear()
}

/** `code` as shown: `7K3M-9QXT`. */
class PairingOffer(val uri: String, val code: String, val expiresAtMs: Long)

data class LinkStatus(
    val listening: Boolean, val port: Int, val problem: String?, val headsetName: String?, val connected: Boolean,
    val synced: Boolean, val lastSyncMs: Long?, val rejected: List<RejectedDoc>, val offerOpen: Boolean,
)

class LinkServer(
    me: PhoneIdentity,
    documents: Documents,
    pairing: PairingStore,
    sensors: PhoneSensors,
    clock: LinkClock,
    addresses: () -> List<String>,
    offers: OfferBook,
    log: LinkLog,
    listenHost: String = "0.0.0.0",
) {
    val status: StateFlow<LinkStatus> get() = TODO("android-7")
    suspend fun start(port: Int = Contract.DEFAULT_PORT): Unit = TODO("android-7")
    suspend fun stop(): Unit = TODO("android-7")
    suspend fun startPairing(): PairingOffer = TODO("android-7")
    fun cancelPairing(): Unit = TODO("android-7")
    suspend fun forget(): Unit = TODO("android-7")

    /** False when not connected. */
    suspend fun align(): Boolean = TODO("android-7")
}
