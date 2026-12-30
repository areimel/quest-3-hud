using System.Collections.Generic;
using Newtonsoft.Json;

namespace Hud.Core
{
    /// <summary>
    /// The paired PC, saved as <c>pairing.json</c> in the private folder. It holds the long-term secret:
    /// never log it.
    /// </summary>
    public sealed class PairingRecord
    {
        public const int CurrentVersion = 1;

        public int Version { get; set; } = CurrentVersion;
        public string PcId { get; set; } = "";
        public string PcName { get; set; } = "";

        /// <summary>The PC's addresses, the last one that worked first.</summary>
        public List<string> Addresses { get; set; } = new List<string>();

        public int Port { get; set; } = LinkProtocol.DefaultPort;

        /// <summary>The device secret, base64url.</summary>
        public string Secret { get; set; } = "";

        /// <summary>The id this headset paired as.</summary>
        public string DeviceId { get; set; } = "";

        /// <summary>False when the record cannot be used to reconnect.</summary>
        [JsonIgnore]
        public bool IsValid
        {
            get
            {
                byte[] secret;
                return LinkProof.IsDeviceId(PcId, LinkProof.PcPrefix)
                    && LinkProof.IsDeviceId(DeviceId, LinkProof.HeadsetPrefix)
                    && Addresses != null && Addresses.Count > 0 && Port >= 1 && Port <= 65535
                    && TryGetSecret(out secret);
            }
        }

        public bool TryGetSecret(out byte[] secret)
        {
            return LinkProof.TryBase64Url(Secret, LinkProtocol.DeviceSecretBytes, out secret);
        }

        /// <summary>Drops addresses that are repeated or not local.</summary>
        public void Normalise()
        {
            Version = CurrentVersion;
            if (PcName == null) PcName = "";
            var kept = new List<string>();
            if (Addresses != null)
                foreach (string address in Addresses)
                    if (PairingPayload.IsLocalIPv4(address) && !kept.Contains(address)) kept.Add(address);
            Addresses = kept;
        }

        /// <summary>Moves the address that just worked to the front.</summary>
        public void Prefer(string address)
        {
            if (Addresses.Remove(address)) Addresses.Insert(0, address);
        }
    }
}
