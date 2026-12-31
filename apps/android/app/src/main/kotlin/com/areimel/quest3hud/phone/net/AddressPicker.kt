package com.areimel.quest3hud.phone.net

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.pair.LocalNetwork
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.NetworkState

/** What Android says an interface is. `UNLISTED`: none of its networks, as with the phone's own hotspot. */
enum class AndroidKind { WIFI_OR_ETHERNET, CELLULAR, VPN, UNLISTED }

class Interface(
    val name: String,
    val up: Boolean,
    val loopback: Boolean,
    val ipv4: List<String>,
    val kind: AndroidKind,
)

/** Which of the phone's addresses the headset is told about (protocol 3.2). */
object AddressPicker {
    /**
     * Mobile, tunnel and peer-to-peer interfaces by name. Mobile networks use local address ranges, and
     * some of their interfaces are in no network Android lists.
     */
    private val NEVER = Regex("^(rmnet|ccmni|pdp|clat|v4-|tun|dummy|p2p|wwan|seth|umts|ppp|ipsec).*")

    fun pick(interfaces: List<Interface>): NetworkState {
        val usable = interfaces.filter {
            it.up && !it.loopback && it.kind != AndroidKind.CELLULAR && it.kind != AndroidKind.VPN &&
                !NEVER.matches(it.name)
        }
        val chosen = usable
            .flatMap { found -> found.ipv4.filter(::reachable).map { it to found } }
            .sortedWith(
                compareBy<Pair<String, Interface>> { (ip, _) -> ip.startsWith("169.254.") }
                    .thenBy { (_, found) -> found.kind != AndroidKind.UNLISTED }
                    .thenBy { (_, found) -> found.name }
                    .thenBy { (ip, _) -> ip },
            )
            .distinctBy { it.first }
            .take(Contract.MAX_PC_ADDRESSES)
        val kind = when {
            chosen.isEmpty() -> NetworkKind.NONE
            chosen.any { it.second.kind == AndroidKind.UNLISTED } -> NetworkKind.HOTSPOT
            else -> NetworkKind.WIFI
        }
        return NetworkState(kind, chosen.map { it.first })
    }

    /**
     * The network as the location rule sees it: `WIFI` whenever the phone is joined to one, also while it
     * runs a hotspot besides, since the server does not say which of the two the headset came in on.
     */
    fun exposure(interfaces: List<Interface>): NetworkKind =
        if (interfaces.any { it.up && !it.loopback && it.kind == AndroidKind.WIFI_OR_ETHERNET }) {
            NetworkKind.WIFI
        } else {
            pick(interfaces).kind
        }

    private fun reachable(ip: String): Boolean = !ip.startsWith("127.") && LocalNetwork.isLocalAddress(ip)
}
