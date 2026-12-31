package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.phone.NetworkKind
import kotlinx.coroutines.flow.StateFlow

/** Link traffic is not encrypted: a place leaves the phone only on its own hotspot, or if the owner allows it. */
fun locationSharingAllowed(network: NetworkKind, shareOnWifi: Boolean): Boolean =
    network == NetworkKind.HOTSPOT || shareOnWifi

/**
 * Implemented by the controller that [createSensorController] returns: `graph.sensors as LocationSharing`.
 * While location is not allowed, the location source does not run and no reading holds a place.
 */
interface LocationSharing {
    /** "Share location on Wi-Fi networks". Off by default, saved by the controller. */
    val shareOnWifi: StateFlow<Boolean>
    fun setShareOnWifi(on: Boolean)

    /** True when the location switch is on but a shared Wi-Fi network is keeping location back. */
    val withheld: StateFlow<Boolean>

    /** The service passes on every network state. Until it has, the network counts as [NetworkKind.NONE]. */
    fun setNetwork(kind: NetworkKind)
}
