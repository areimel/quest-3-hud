package com.areimel.quest3hud.phone.net

import android.content.Context
import android.net.ConnectivityManager
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.NetworkState
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.net.Inet4Address
import java.net.NetworkInterface
import java.net.SocketException

private const val POLL_MS = 5_000L

/**
 * The phone's addresses, kept current. Never reads a network's name, so no location permission is needed.
 *
 * @param onExposure told [AddressPicker.exposure] at the first look and whenever it changes
 */
class NetworkWatcher(
    context: Context,
    private val scope: CoroutineScope,
    private val onExposure: (NetworkKind) -> Unit,
) {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private val current = MutableStateFlow(NetworkState(NetworkKind.NONE, emptyList()))
    val state: StateFlow<NetworkState> = current.asStateFlow()

    private var exposure: NetworkKind? = null
    private var poll: Job? = null

    init {
        val request = NetworkRequest.Builder().removeCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN).build()
        connectivity.registerNetworkCallback(
            request,
            object : ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: Network) = refreshSoon()
                override fun onLost(network: Network) = refreshSoon()
                override fun onLinkPropertiesChanged(network: Network, linkProperties: LinkProperties) = refreshSoon()
            },
        )
        refreshSoon()
    }

    fun refreshSoon() {
        scope.launch { refresh() }
    }

    @Synchronized
    fun refresh(): NetworkState {
        val interfaces = read()
        val kind = AddressPicker.exposure(interfaces)
        if (kind != exposure) {
            exposure = kind
            onExposure(kind)
        }
        return AddressPicker.pick(interfaces).also { current.value = it }
    }

    /** A hotspot that starts or stops gives no callback. */
    @Synchronized
    fun setPolling(on: Boolean) {
        poll?.cancel()
        poll = if (!on) {
            null
        } else {
            scope.launch {
                while (isActive) {
                    refresh()
                    delay(POLL_MS)
                }
            }
        }
    }

    private fun read(): List<Interface> {
        val kinds = listedKinds()
        return try {
            NetworkInterface.getNetworkInterfaces()?.toList().orEmpty().mapNotNull { found ->
                try {
                    Interface(
                        found.name, found.isUp, found.isLoopback,
                        found.inetAddresses.toList().filterIsInstance<Inet4Address>().mapNotNull { it.hostAddress },
                        kinds[found.name] ?: AndroidKind.UNLISTED,
                    )
                } catch (e: SocketException) {
                    null // gone while being read
                }
            }
        } catch (e: SocketException) {
            emptyList()
        }
    }

    /** By interface name. A VPN wins over cellular, and cellular over the rest. */
    @Suppress("DEPRECATION") // `allNetworks` is the only way to ask without waiting for callbacks
    private fun listedKinds(): Map<String, AndroidKind> {
        val kinds = HashMap<String, AndroidKind>()
        for (network in connectivity.allNetworks) {
            val name = connectivity.getLinkProperties(network)?.interfaceName ?: continue
            val capabilities = connectivity.getNetworkCapabilities(network) ?: continue
            val kind = when {
                capabilities.hasTransport(NetworkCapabilities.TRANSPORT_VPN) -> AndroidKind.VPN
                capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> AndroidKind.CELLULAR
                else -> AndroidKind.WIFI_OR_ETHERNET
            }
            val held = kinds[name]
            if (held == null || kind.ordinal > held.ordinal) kinds[name] = kind
        }
        return kinds
    }
}
