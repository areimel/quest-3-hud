package com.areimel.quest3hud.phone.net

import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.NetworkState
import org.junit.Assert.assertEquals
import org.junit.Test

class AddressPickerTest {
    private fun on(name: String, ip: String, kind: AndroidKind = AndroidKind.UNLISTED) =
        Interface(name, up = true, loopback = false, ipv4 = listOf(ip), kind = kind)

    private val loopback = Interface("lo", up = true, loopback = true, listOf("127.0.0.1"), AndroidKind.UNLISTED)
    private val mobile = on("rmnet_data0", "10.20.30.40", AndroidKind.CELLULAR)
    private val hotspot = on("swlan0", "192.168.43.1")
    private val wifi = on("wlan0", "192.168.1.20", AndroidKind.WIFI_OR_ETHERNET)

    private fun pick(vararg interfaces: Interface) = AddressPicker.pick(interfaces.toList())

    private val none = NetworkState(NetworkKind.NONE, emptyList())

    @Test
    fun hotspotOverMobileData() {
        assertEquals(NetworkState(NetworkKind.HOTSPOT, listOf("192.168.43.1")), pick(loopback, mobile, hotspot))
    }

    @Test
    fun homeWifi() {
        assertEquals(NetworkState(NetworkKind.WIFI, listOf("192.168.1.20"), onWifi = true), pick(loopback, wifi, mobile))
    }

    @Test
    fun theHotspotComesFirstButAJoinedWifiStillCounts() {
        assertEquals(
            NetworkState(NetworkKind.HOTSPOT, listOf("192.168.43.1", "192.168.1.20"), onWifi = true),
            pick(wifi, hotspot),
        )
        assertEquals(NetworkKind.WIFI, AddressPicker.exposure(listOf(wifi, hotspot)))
        assertEquals(NetworkKind.HOTSPOT, AddressPicker.exposure(listOf(mobile, hotspot)))
        assertEquals(NetworkKind.NONE, AddressPicker.exposure(listOf(mobile)))
    }

    @Test
    fun mobileDataAloneGivesNothing() {
        // Also a second mobile interface that Android does not list.
        assertEquals(none, pick(loopback, mobile, on("rmnet_data1", "100.64.1.2"), on("v4-rmnet0", "192.168.0.4")))
        assertEquals(none, pick(on("ccmni0", "10.0.0.2"), on("usb9", "10.1.1.1", AndroidKind.CELLULAR)))
    }

    @Test
    fun aVpnIsNeverUsed() {
        val vpn = on("wg0", "10.8.0.2", AndroidKind.VPN)
        assertEquals(listOf("192.168.1.20"), pick(vpn, on("tun0", "10.9.0.2"), wifi).addresses)
    }

    @Test
    fun anUnknownUnlistedInterfaceIsOfferedButNotTakenForTheHotspot() {
        assertEquals(NetworkState(NetworkKind.WIFI, listOf("192.168.7.1")), pick(on("zz7", "192.168.7.1")))
        assertEquals(NetworkKind.WIFI, AddressPicker.exposure(listOf(hotspot, on("eth1", "192.168.7.1"))))
    }

    @Test
    fun publicDownAndTooManyAreLeftOut() {
        val down = Interface("ap0", up = false, loopback = false, listOf("192.168.9.1"), AndroidKind.UNLISTED)
        assertEquals(none, pick(down, on("ap1", "8.8.8.8")))
        val many = (1..6).map { on("ap$it", "192.168.$it.1") }
        assertEquals(4, AddressPicker.pick(many).addresses.size)
    }

    private var at = 0L
    private val kinds = InterfaceKinds { at }

    private fun exposureOf(vararg listed: ListedNetwork): NetworkKind {
        val kind = kinds.of(listed.toList())["wlan0"] ?: AndroidKind.UNLISTED
        return AddressPicker.exposure(listOf(on("wlan0", "192.168.1.20", kind)), kinds.unsure(listed.toList()))
    }

    @Test
    fun aNetworkWithoutCapabilitiesCountsAsWifi() {
        assertEquals(NetworkKind.WIFI, exposureOf(ListedNetwork("wlan0", null)))
    }

    @Test
    fun aDelistedWifiStaysWifiForTenSeconds() {
        val listed = ListedNetwork("wlan0", AndroidKind.WIFI_OR_ETHERNET)
        assertEquals(NetworkKind.WIFI, exposureOf(listed))
        at = 60_000 // long after the last look: counted from when it is first missed
        assertEquals(NetworkKind.WIFI, exposureOf())
        at += 9_999
        assertEquals(NetworkKind.WIFI, exposureOf())
        at += 1
        assertEquals(NetworkKind.HOTSPOT, exposureOf())
    }

    @Test
    fun aRelistedWifiStartsItsTenSecondsAgain() {
        val listed = ListedNetwork("wlan0", AndroidKind.WIFI_OR_ETHERNET)
        exposureOf(listed)
        exposureOf()
        at = 8_000
        exposureOf(listed)
        at = 12_000
        assertEquals(NetworkKind.WIFI, exposureOf())
    }

    @Test
    fun whatIsListedWinsOverAHeldWifi() {
        exposureOf(ListedNetwork("wlan0", AndroidKind.WIFI_OR_ETHERNET))
        assertEquals(AndroidKind.VPN, kinds.of(listOf(ListedNetwork("wlan0", AndroidKind.VPN)))["wlan0"])
    }

    @Test
    fun aWifiWithNoInterfaceNameMakesTheHotspotUnsure() {
        assertEquals(NetworkKind.WIFI, exposureOf(ListedNetwork(null, AndroidKind.WIFI_OR_ETHERNET)))
        assertEquals(NetworkKind.WIFI, exposureOf(ListedNetwork(null, null)))
    }

    @Test
    fun anUnnamedMobileOrVpnNetworkDoesNotHideTheHotspot() {
        val listed = listOf(ListedNetwork(null, AndroidKind.CELLULAR), ListedNetwork(null, AndroidKind.VPN))
        assertEquals(NetworkKind.HOTSPOT, AddressPicker.exposure(listOf(hotspot), kinds.unsure(listed)))
    }

    @Test
    fun theUsualHotspotNamesAreKnown() {
        for (name in listOf("wlan0", "wlan2", "swlan0", "ap0", "softap0", "ap_br_wlan2")) {
            assertEquals(name, NetworkKind.HOTSPOT, AddressPicker.exposure(listOf(on(name, "192.168.43.1"))))
        }
    }
}
