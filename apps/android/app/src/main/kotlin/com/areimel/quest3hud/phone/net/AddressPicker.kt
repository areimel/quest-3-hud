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

/** A network as Android lists it. `kind` is null when it gives no capabilities, which counts as Wi-Fi. */
class ListedNetwork(val interfaceName: String, val kind: AndroidKind?)

private const val WIFI_HELD_MS = 10_000L

/**
 * The kind of each interface. One that was Wi-Fi stays so for [WIFI_HELD_MS] after it is no longer listed:
 * a network being dropped must not pass for the phone's own hotspot while the interface keeps its address.
 *
 * @param now a monotonic clock
 */
class InterfaceKinds(private val now: () -> Long) {
    /** By interface name: when it was first missed, or null while it is listed as Wi-Fi. */
    private val wifi = HashMap<String, Long?>()

    /** A name not in the answer is in no network. A VPN wins over cellular, and cellular over the rest. */
    fun of(listed: List<ListedNetwork>): Map<String, AndroidKind> {
        val kinds = HashMap<String, AndroidKind>()
        for (network in listed) {
            val kind = network.kind ?: AndroidKind.WIFI_OR_ETHERNET
            val held = kinds[network.interfaceName]
            if (held == null || kind.ordinal > held.ordinal) kinds[network.interfaceName] = kind
        }
        val at = now()
        for ((name, kind) in kinds) if (kind == AndroidKind.WIFI_OR_ETHERNET) wifi[name] = null
        val entries = wifi.entries.iterator()
        while (entries.hasNext()) {
            val entry = entries.next()
            if (kinds[entry.key] == AndroidKind.WIFI_OR_ETHERNET) continue
            val missed = entry.value ?: at.also { entry.setValue(it) }
            if (at - missed >= WIFI_HELD_MS) {
                entries.remove()
            } else if (entry.key !in kinds) {
                kinds[entry.key] = AndroidKind.WIFI_OR_ETHERNET
            }
        }
        return kinds
    }
}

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
        val onWifi = interfaces.any { it.up && !it.loopback && it.kind == AndroidKind.WIFI_OR_ETHERNET }
        return NetworkState(kind, chosen.map { it.first }, onWifi)
    }

    /**
     * The network as the location rule sees it: `WIFI` whenever the phone is joined to one, also while it
     * runs a hotspot besides, since the server does not say which of the two the headset came in on.
     */
    fun exposure(interfaces: List<Interface>): NetworkKind =
        pick(interfaces).let { if (it.onWifi) NetworkKind.WIFI else it.kind }

    private fun reachable(ip: String): Boolean = !ip.startsWith("127.") && LocalNetwork.isLocalAddress(ip)
}
