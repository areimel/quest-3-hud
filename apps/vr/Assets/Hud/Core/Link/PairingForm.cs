using System.Globalization;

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
            if (PairingPayload.TryParseTyped(text, anyCode, out payload) != PairingParse.Ok) return NeedAddress;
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
                if (Address.Length == 0) return NeedAddress;
                return Code.Length == 0 ? NeedCode : null;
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
            long minutes = (nowMs - lastMs) / 60000;
            if (minutes < 1) return "Last sync just now";     // also a clock stepped back
            if (minutes < 60) return Ago(minutes, "min");
            return minutes < 24 * 60 ? Ago(minutes / 60, "h") : Ago(minutes / (24 * 60), "d");
        }

        static string Ago(long amount, string unit)
        {
            return "Last sync " + amount.ToString(CultureInfo.InvariantCulture) + " " + unit + " ago";
        }
    }
}
