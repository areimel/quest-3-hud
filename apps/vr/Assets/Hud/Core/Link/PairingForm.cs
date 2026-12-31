namespace Hud.Core
{
    /// <summary>
    /// What the wearer types to pair by code, and the words for it. The rules are those of
    /// <see cref="PairingPayload"/>. Held in memory only, and never logged.
    /// </summary>
    public sealed class PairingForm
    {
        public const string NeedAddress = "Enter the PC's local IP address.";
        public const string NeedCode = "Enter the code shown on the PC.";
        public const string BadPort = "The port is a number from 1 to 65535.";
        public const string BadCode = "The code has 8 letters and digits.";

        /// <summary>A good address, for checking a port or a code by itself.</summary>
        const string AnyAddress = "192.168.1.1";

        readonly PeerKind peer;

        /// <param name="peer">What is being paired; only the words differ.</param>
        public PairingForm(PeerKind peer = PeerKind.Pc) { this.peer = peer; }

        public static string NeedAddressFor(PeerKind peer)
        {
            return peer == PeerKind.Pc ? NeedAddress : "Enter the " + PeerKinds.NameOf(peer) + "'s local IP address.";
        }

        public static string NeedCodeFor(PeerKind peer)
        {
            return peer == PeerKind.Pc ? NeedCode : "Enter the code shown on the " + PeerKinds.NameOf(peer) + ".";
        }

        /// <summary>Without a port; empty until a good one is entered.</summary>
        public string Address { get; private set; } = "";

        /// <summary>0 for the usual one.</summary>
        public int Port { get; private set; }

        /// <summary>Normalised; empty until a good one is entered.</summary>
        public string Code { get; private set; } = "";

        /// <summary>Takes an address, with or without ":port". Returns what is wrong, or null.</summary>
        public string SetAddress(string typed)
        {
            string text = (typed ?? "").Trim();
            Address = "";
            if (text.Length == 0) return null;

            var anyCode = new string(LinkProtocol.CodeAlphabet[0], LinkProtocol.CodeLength);
            PairingPayload payload;
            if (PairingPayload.TryParseTyped(text, anyCode, out payload) != PairingParse.Ok) return NeedAddressFor(peer);
            Address = payload.Addresses[0];
            if (text.IndexOf(':') >= 0) Port = payload.Port;
            return null;
        }

        /// <summary>Empty goes back to the usual port. Returns what is wrong, or null.</summary>
        public string SetPort(string typed)
        {
            string text = (typed ?? "").Trim();
            Port = 0;
            if (text.Length == 0) return null;

            var anyCode = new string(LinkProtocol.CodeAlphabet[0], LinkProtocol.CodeLength);
            PairingPayload payload;
            if (PairingPayload.TryParseTyped(AnyAddress + ":" + text, anyCode, out payload) != PairingParse.Ok)
                return BadPort;
            Port = payload.Port;
            return null;
        }

        /// <summary>Returns what is wrong, or null.</summary>
        public string SetCode(string typed)
        {
            string code = PairingPayload.NormaliseCode(typed);
            Code = code ?? "";
            return code != null || string.IsNullOrWhiteSpace(typed) ? null : BadCode;
        }

        /// <summary>What is still missing before connecting, or null.</summary>
        public string Missing
        {
            get
            {
                if (Address.Length == 0) return NeedAddressFor(peer);
                return Code.Length == 0 ? NeedCodeFor(peer) : null;
            }
        }

        public void Clear()
        {
            Address = Code = "";
            Port = 0;
        }

        /// <summary>"Last sync 5 min ago"; <paramref name="lastMs"/> 0 means none yet.</summary>
        public static string LastSync(long lastMs, long nowMs)
        {
            if (lastMs <= 0) return "Not synced yet";
            return "Last sync " + WeatherApi.FormatAge(lastMs, nowMs);
        }
    }
}
