using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// The shipped profiles as documents. An untouched one is not a document (protocol 5.3), and a body
    /// equal to the shipped arrangement is applied with <see cref="ProfileStore.Reset"/>.
    /// </summary>
    public sealed class ShippedProfiles
    {
        readonly Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <param name="defaults">The JSON texts that <see cref="ProfileStore"/> is built from.</param>
        public ShippedProfiles(IEnumerable<string> defaults)
        {
            foreach (string json in defaults)
            {
                Profile p;
                if (!HudJson.TryRead(json, out p) || string.IsNullOrEmpty(p.Id)) continue;
                p.Normalise();
                hashes[p.Id] = HudDocuments.Hash(HudDocuments.Write(p));
            }
        }

        public bool IsShipped(string id) { return id != null && hashes.ContainsKey(id); }

        /// <summary>True when the profile is a shipped one and its synced body is the shipped one.</summary>
        public bool Matches(Profile p)
        {
            string hash;
            return p != null && p.Id != null && hashes.TryGetValue(p.Id, out hash)
                && hash == HudDocuments.Hash(HudDocuments.Write(p));
        }
    }
}
