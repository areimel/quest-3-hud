using System;
using System.Net;
using System.Net.Sockets;

namespace Hud.Core
{
    /// <summary>
    /// Tells a server on the wearer's own network from one on the internet. Plain HTTP carries the
    /// picture and the API key unencrypted, so it is allowed only to a local address.
    /// </summary>
    public static class LocalNetwork
    {
        public const string NeedsHttps = "Use https for servers outside your network.";

        static readonly string[] LocalSuffixes = { ".local", ".lan", ".home", ".internal", ".home.arpa", ".localdomain" };

        /// <summary>True for loopback, private and link-local addresses, and for names that only resolve at home.</summary>
        public static bool IsLocalHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            host = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (host.StartsWith("[", StringComparison.Ordinal) && host.EndsWith("]", StringComparison.Ordinal))
                host = host.Substring(1, host.Length - 2);
            if (host.Length == 0) return false;

            IPAddress ip;
            if (IPAddress.TryParse(host, out ip)) return IsLocalAddress(ip);

            if (host == "localhost") return true;
            if (host.IndexOf('.') < 0) return true;     // a bare machine name, such as "homelab"
            foreach (var suffix in LocalSuffixes)
                if (host.EndsWith(suffix, StringComparison.Ordinal)) return true;
            return false;
        }

        static bool IsLocalAddress(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip)) return true;
            byte[] b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                return b[0] == 10
                    || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                    || (b[0] == 192 && b[1] == 168)
                    || (b[0] == 169 && b[1] == 254)
                    || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);    // carrier-grade and mesh VPN range
            }
            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (ip.IsIPv4MappedToIPv6) return IsLocalAddress(ip.MapToIPv4());
                return (b[0] & 0xFE) == 0xFC                        // unique local, fc00::/7
                    || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80);     // link-local, fe80::/10
            }
            return false;
        }
    }
}
