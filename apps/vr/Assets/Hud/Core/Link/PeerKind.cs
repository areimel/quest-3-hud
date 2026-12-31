using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>What the headset can be linked to, one of each at most.</summary>
    public enum PeerKind { Pc, Phone }

    /// <summary>The one place that knows how the kinds of peer differ: ids, wire names, words, documents.</summary>
    public static class PeerKinds
    {
        /// <summary>As the contract writes it.</summary>
        public const string DeviceIdPattern = "^(hs|pc|ph)_[0-9a-f]{16}$";
        public const string PcWire = "pc", PhoneWire = "phone";

        /// <summary>What a phone keeps a copy of. Scans and their pictures stay between headset and PC.</summary>
        public static readonly IReadOnlyList<string> PhoneDocumentKinds = Array.AsReadOnly(new[]
            { DocumentIds.ProfileKind, DocumentIds.NotesKind, DocumentIds.Timer, DocumentIds.Weather, DocumentIds.Prefs });

        /// <summary>What the device ids of this kind start with.</summary>
        public static string PrefixOf(PeerKind kind)
        {
            return kind == PeerKind.Phone ? LinkProof.PhonePrefix : LinkProof.PcPrefix;
        }

        /// <summary>As <c>challenge</c> and the contract write the kind.</summary>
        public static string WireOf(PeerKind kind) { return kind == PeerKind.Phone ? PhoneWire : PcWire; }

        /// <summary>Null means a PC, which is all there was before phones; unknown text is false.</summary>
        public static bool TryRead(string wire, out PeerKind kind)
        {
            kind = wire == PhoneWire ? PeerKind.Phone : PeerKind.Pc;
            return wire == null || wire == PcWire || wire == PhoneWire;
        }

        /// <summary>The kind of a PC's or a phone's id; false for any other text, a headset's id included.</summary>
        public static bool TryOfId(string deviceId, out PeerKind kind)
        {
            kind = LinkProof.IsDeviceId(deviceId, LinkProof.PhonePrefix) ? PeerKind.Phone : PeerKind.Pc;
            return kind == PeerKind.Phone || LinkProof.IsDeviceId(deviceId, LinkProof.PcPrefix);
        }

        /// <summary>A headset, a PC or a phone: whatever a revision may name.</summary>
        public static bool IsDevice(string deviceId)
        {
            PeerKind kind;
            return LinkProof.IsDeviceId(deviceId, LinkProof.HeadsetPrefix) || TryOfId(deviceId, out kind);
        }

        /// <summary>"PC" or "phone", for sentences.</summary>
        public static string NameOf(PeerKind kind) { return kind == PeerKind.Phone ? "phone" : "PC"; }

        /// <summary>Told when the code or address of the other kind was given.</summary>
        public static string WrongKind(PeerKind expected)
        {
            return expected == PeerKind.Phone
                ? "That is a PC. Pair it on the PC page."
                : "That is a phone. Pair it on the Phone page.";
        }

        /// <summary>
        /// The document kinds a server holds; null for all. A phone never gets more than
        /// <see cref="PhoneDocumentKinds"/>, whatever it claims.
        /// </summary>
        /// <param name="docKinds">From <c>welcome</c>; null when absent.</param>
        public static HashSet<string> Served(PeerKind kind, IEnumerable<string> docKinds)
        {
            if (kind != PeerKind.Phone)
                return docKinds == null ? null : new HashSet<string>(docKinds, StringComparer.Ordinal);
            var served = new HashSet<string>(PhoneDocumentKinds, StringComparer.Ordinal);
            if (docKinds != null) served.IntersectWith(docKinds);
            return served;
        }
    }
}
