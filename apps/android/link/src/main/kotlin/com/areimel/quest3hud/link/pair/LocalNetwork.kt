// Who may connect (protocol 2), as isLocalHost in pairUri.ts and isAllowedHostHeader in http.ts.
// Text is parsed here: java.net.InetAddress would look a name up.
package com.areimel.quest3hud.link.pair

object LocalNetwork {
    private val DECIMAL = Regex("0|[1-9][0-9]{0,2}")
    private val HEX_GROUP = Regex("[0-9a-f]{1,4}")
    private val ZONE = Regex("%[0-9a-z._-]+$")
    private val HOST_HEADER = Regex("(?:\\[([^\\]]*)]|([^:\\[\\]]*))(?::[0-9]{1,5})?")

    /** Loopback, private and link-local IP addresses and "localhost". Any other name is never local. */
    fun isLocalAddress(ip: String): Boolean {
        var text = ip.trim().trimEnd('.').lowercase()
        if (text.length >= 2 && text.startsWith('[') && text.endsWith(']')) text = text.substring(1, text.length - 1)
        parseIpv4(text)?.let { return isLocalIpv4(it) }
        parseIpv6(text)?.let { return isLocalIpv6(it) }
        return text == "localhost"
    }

    /** An IP literal or `localhost`, with or without a port: a name would allow DNS rebinding. */
    fun isAllowedHostHeader(header: String?): Boolean {
        val match = HOST_HEADER.matchEntire(header ?: return false) ?: return false
        val bracketed = match.groups[1]?.value
        if (bracketed != null) return parseIpv6(bracketed.lowercase()) != null
        val plain = match.groups[2]?.value.orEmpty()
        return parseIpv4(plain) != null || plain.lowercase() == "localhost"
    }

    /** A pairing address: a local IPv4 literal, exactly as written. */
    internal fun isLocalIpv4Literal(text: String): Boolean = parseIpv4(text)?.let(::isLocalIpv4) == true

    /** Four plain decimal numbers. Short, octal and hex spellings are refused. */
    private fun parseIpv4(host: String): List<Int>? {
        val parts = host.split('.')
        if (parts.size != 4 || !parts.all(DECIMAL::matches)) return null
        return parts.map(String::toInt).takeIf { bytes -> bytes.all { it <= 255 } }
    }

    /** The eight 16-bit groups of lowercase text, or null. A zone id (`%eth0`) is allowed and ignored. */
    private fun parseIpv6(host: String): List<Int>? {
        val halves = host.replace(ZONE, "").split("::")
        if (halves.size > 2) return null
        val compressed = halves.size == 2
        val left = groups(halves[0], mayEndInIpv4 = !compressed) ?: return null
        if (!compressed) return left.takeIf { it.size == 8 }
        val right = groups(halves[1], mayEndInIpv4 = true) ?: return null
        val missing = 8 - left.size - right.size
        return if (missing < 1) null else left + List(missing) { 0 } + right
    }

    /** Colon-separated hex groups; the last part may be a dotted IPv4 address, worth two groups. */
    private fun groups(text: String, mayEndInIpv4: Boolean): List<Int>? {
        if (text.isEmpty()) return emptyList()
        val parts = text.split(':')
        val result = mutableListOf<Int>()
        for ((index, part) in parts.withIndex()) {
            if (mayEndInIpv4 && index == parts.lastIndex && '.' in part) {
                val (a, b, c, d) = parseIpv4(part) ?: return null
                result.add(a shl 8 or b)
                result.add(c shl 8 or d)
            } else {
                if (!HEX_GROUP.matches(part)) return null
                result.add(part.toInt(16))
            }
        }
        return result
    }

    private fun isLocalIpv4(bytes: List<Int>): Boolean {
        val (a, b) = bytes
        return a == 127 ||
            a == 10 ||
            (a == 172 && b in 16..31) ||
            (a == 192 && b == 168) ||
            (a == 169 && b == 254) ||
            (a == 100 && b in 64..127) // carrier-grade and mesh VPN range
    }

    private fun isLocalIpv6(groups: List<Int>): Boolean {
        fun zeroUpTo(end: Int) = groups.take(end).all { it == 0 }
        if (zeroUpTo(7) && groups[7] == 1) return true // ::1
        if (zeroUpTo(5) && groups[5] == 0xffff) {
            return isLocalIpv4(listOf(groups[6] shr 8, groups[6] and 255, groups[7] shr 8, groups[7] and 255))
        }
        return (groups[0] and 0xfe00) == 0xfc00 || (groups[0] and 0xffc0) == 0xfe80
    }
}
