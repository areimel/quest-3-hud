package com.areimel.quest3hud.phone

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import kotlinx.coroutines.flow.StateFlow

/** The phone's sensors with the owner's switches. */
interface SensorController : PhoneSensors {
    val enabled: StateFlow<Set<SensorGroup>>
    fun setEnabled(group: SensorGroup, on: Boolean)
    val readings: StateFlow<SensorSnapshot>
    val wanted: StateFlow<Set<SensorGroup>>
    fun sharingStarted()
    fun sharingStopped()
    fun permissionsChanged()
}

enum class NetworkKind { HOTSPOT, WIFI, NONE }

/** `addresses`: best first. `onWifi`: joined to a Wi-Fi network, also while the hotspot is the best one. */
data class NetworkState(val kind: NetworkKind, val addresses: List<String>, val onWifi: Boolean = false)

/** The foreground sharing service, as the screens see it. */
interface Sharing {
    val on: StateFlow<Boolean>
    val link: StateFlow<LinkStatus>
    val offer: StateFlow<PairingOffer?>
    val network: StateFlow<NetworkState>
    fun start()
    fun stop()
    suspend fun startPairing()
    fun cancelPairing()
    suspend fun forget()
    suspend fun align(): Boolean
    fun permissionsChanged()
}

interface AppGraph {
    val documents: Documents
    val actions: PhoneActions
    val clock: LinkClock
    val sensors: SensorController
    val sharing: Sharing
}
