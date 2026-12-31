package com.areimel.quest3hud.link.pair

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LocalNetworkTest {
    private fun local(vararg addresses: String) =
        addresses.forEach { assertTrue(it, LocalNetwork.isLocalAddress(it)) }

    private fun foreign(vararg addresses: String) =
        addresses.forEach { assertFalse(it, LocalNetwork.isLocalAddress(it)) }

    @Test
    fun ipv4RangeEdges() {
        local("127.0.0.1", "127.255.255.255", "10.0.0.0", "10.255.255.255", "172.16.0.0", "172.31.255.255")
        local("192.168.0.0", "192.168.255.255", "169.254.0.0", "169.254.255.255", "100.64.0.0", "100.127.255.255")
        foreign("126.255.255.255", "128.0.0.0", "9.255.255.255", "11.0.0.0", "172.15.255.255", "172.32.0.0")
        foreign("192.167.255.255", "192.169.0.0", "169.253.255.255", "169.255.0.0", "100.63.255.255", "100.128.0.0")
        foreign("8.8.8.8", "0.0.0.0")
    }

    @Test
    fun otherSpellingsAndNamesAreRefused() {
        foreign("10.1", "010.0.0.1", "10.0.0.01", "0x0a.0.0.1", "167772161", "10.0.0.256", "10.0.0.1.5", "")
        foreign("mypc.local", "example.com", "10.0.0.1.example.com", "localhost.example.com", "fc00.example")
        local("localhost", "LOCALHOST", "localhost.", " 10.0.0.1 ")
    }

    @Test
    fun ipv6AndMapped() {
        local("::1", "0:0:0:0:0:0:0:1", "[::1]", "fc00::", "fdff:ffff::1", "fe80::1", "febf::1", "FE80::1%wlan0")
        local("::ffff:192.168.1.1", "::ffff:c0a8:101", "[::ffff:10.0.0.1]", "0:0:0:0:0:ffff:127.0.0.1")
        foreign("::", "::2", "fbff::1", "fe00::1", "fec0::1", "2001:db8::1", "::ffff:8.8.8.8", "::192.168.1.1")
        foreign("fe80:::1", "fe80::1::2", "1:2:3:4:5:6:7", "1:2:3:4:5:6:7:8:9", "fe80::12345", "fe80::g")
        foreign("::ffff:010.0.0.1", "10.0.0.1::", "fe80:1:2:3:4:5:6::7")
    }

    @Test
    fun hostHeader() {
        for (ok in listOf("192.168.1.2", "192.168.1.2:47800", "8.8.8.8", "localhost:1", "LocalHost", "[::1]", "[FE80::1%eth0]:47800")) {
            assertTrue(ok, LocalNetwork.isAllowedHostHeader(ok))
        }
        val bad = listOf(
            null, "", "evil.example", "evil.example:47800", "::1", "[192.168.1.2]", "[evil]", "010.0.0.1",
            "192.168.1.2:", "192.168.1.2:123456", "192.168.1.2:80:80", "localhost.", " localhost",
        )
        for (header in bad) assertFalse("$header", LocalNetwork.isAllowedHostHeader(header))
    }
}
