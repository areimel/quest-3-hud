using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Hud.Core
{
    public enum PairingParse
    {
        Ok,
        /// <summary>Some other QR code; keep scanning.</summary>
        NotPairing,
        VersionUnsupported,
        Invalid,
        /// <summary>Typed route only: not a local IP address, or a bad port.</summary>
        BadAddress,
        /// <summary>Typed route only.</summary>
        BadCode
    }

    /// <summary>What the headset learned about an offer, from the QR code or from typing.</summary>
    public sealed class PairingPayload
    {
        const string Scheme = "q3hud://";

        /// <summary>One or two, best first.</summary>
        public List<string> Addresses { get; set; } = new List<string>();

        public int Port { get; set; } = LinkProtocol.DefaultPort;

        /// <summary>Empty on the typed route, where it is learned from <c>challenge</c>.</summary>
        public string PcId { get; set; } = "";

        public string PcName { get; set; } = "";

        /// <summary>What is being paired: said by a QR code, or by the page a code was typed on.</summary>
        public PeerKind Peer { get; set; }

        /// <summary>The pairing secret of a QR code; null on the typed route.</summary>
        public byte[] Secret { get; set; }

        /// <summary>The normalised typed code; null for a QR code.</summary>
        public string Code { get; set; }

        public string Mode { get { return Secret != null ? LinkModes.PairQr : LinkModes.PairCode; } }

        /// <summary>Reads the text of a QR code (protocol 3.2).</summary>
        public static PairingParse TryParseUri(string text, out PairingPayload payload)
        {
            payload = null;
            if (text == null || !text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) return PairingParse.NotPairing;

            string rest = text.Substring(Scheme.Length);
            int question = rest.IndexOf('?');
            string host = question < 0 ? rest : rest.Substring(0, question);
            if (!string.Equals(host, "pair", StringComparison.OrdinalIgnoreCase)) return PairingParse.NotPairing;

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            string query = question < 0 ? "" : rest.Substring(question + 1);
            foreach (string part in query.Split('&'))
            {
                if (part.Length == 0) continue;
                int equals = part.IndexOf('=');
                string key = equals < 0 ? part : part.Substring(0, equals);
                if (values.ContainsKey(key)) return PairingParse.Invalid;
                // Leaves '+' as it is, which the protocol requires.
                values[key] = equals < 0 ? "" : Uri.UnescapeDataString(part.Substring(equals + 1));
            }

            string version, addresses, port, pcId, secretText, name, kind;
            if (!values.TryGetValue("v", out version)) return PairingParse.Invalid;
            if (version != "1") return PairingParse.VersionUnsupported;

            var parsed = new PairingPayload();
            int portNumber;
            byte[] secret;
            // Only a phone says its kind, so that a PC's code is what it always was.
            PeerKind peer = PeerKind.Pc;
            if (values.TryGetValue("k", out kind))
            {
                if (kind != PeerKinds.PhoneWire) return PairingParse.Invalid;
                peer = PeerKind.Phone;
            }
            if (!values.TryGetValue("a", out addresses) || !values.TryGetValue("p", out port)
                || !values.TryGetValue("i", out pcId) || !values.TryGetValue("s", out secretText)
                || !TryPort(port, out portNumber) || !LinkProof.IsDeviceId(pcId, PeerKinds.PrefixOf(peer))
                || !LinkProof.TryBase64Url(secretText, LinkProtocol.PairingSecretBytes, out secret))
                return PairingParse.Invalid;

            foreach (string address in addresses.Split(','))
            {
                if (!IsLocalIPv4(address)) return PairingParse.Invalid;
                parsed.Addresses.Add(address);
            }
            if (parsed.Addresses.Count > LinkProtocol.MaxPcAddressesInQr) return PairingParse.Invalid;

            parsed.Peer = peer;
            parsed.Port = portNumber;
            parsed.PcId = pcId;
            parsed.PcName = values.TryGetValue("n", out name) ? name : "";
            parsed.Secret = secret;
            payload = parsed;
            return PairingParse.Ok;
        }

        /// <summary>Reads a typed address, with or without a port, and code (protocol 3.3).</summary>
        public static PairingParse TryParseTyped(string address, string code, out PairingPayload payload,
            PeerKind peer = PeerKind.Pc)
        {
            payload = null;
            string host = (address ?? "").Trim();
            int port = LinkProtocol.DefaultPort;
            int colon = host.IndexOf(':');
            if (colon >= 0)
            {
                if (!TryPort(host.Substring(colon + 1), out port)) return PairingParse.BadAddress;
                host = host.Substring(0, colon);
            }
            if (!IsLocalIPv4(host)) return PairingParse.BadAddress;

            string normalised = NormaliseCode(code);
            if (normalised == null) return PairingParse.BadCode;

            payload = new PairingPayload { Addresses = new List<string> { host }, Port = port, Code = normalised, Peer = peer };
            return PairingParse.Ok;
        }

        /// <summary>The eight characters of a typed code, or null when it cannot be one.</summary>
        public static string NormaliseCode(string typed)
        {
            if (typed == null) return null;
            var code = new StringBuilder();
            foreach (char typedChar in typed)
            {
                if (typedChar == ' ' || typedChar == '-') continue;
                // ASCII letters only: other characters can upper-case into the alphabet.
                char raw = typedChar >= 'a' && typedChar <= 'z' ? (char)(typedChar - 32) : typedChar;
                char c = raw == 'O' ? '0' : raw == 'I' || raw == 'L' ? '1' : raw;
                if (LinkProtocol.CodeAlphabet.IndexOf(c) < 0) return null;
                code.Append(c);
            }
            return code.Length == LinkProtocol.CodeLength ? code.ToString() : null;
        }

        /// <summary>A plain dotted-quad address on the local network.</summary>
        public static bool IsLocalIPv4(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string[] parts = host.Split('.');
            if (parts.Length != 4) return false;
            foreach (string part in parts)
            {
                int number;
                // A leading zero would be read as octal by some parsers.
                if (!TryDigits(part, 3, out number) || number > 255 || (part.Length > 1 && part[0] == '0')) return false;
            }
            return LocalNetwork.IsLocalHost(host);
        }

        static bool TryPort(string text, out int port)
        {
            return TryDigits(text, 5, out port) && port >= 1 && port <= 65535;
        }

        static bool TryDigits(string text, int maxLength, out int number)
        {
            number = 0;
            return text.Length <= maxLength
                && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }
    }
}
