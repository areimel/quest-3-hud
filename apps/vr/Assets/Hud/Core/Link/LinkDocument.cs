using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>Fixed numbers of link protocol version 1 (docs/companion/protocol.md).</summary>
    public static class LinkProtocol
    {
        public const int Version = 1;
        public const int MinVersion = 1;
        public const int DefaultPort = 47800;
        public const string LinkPath = "/link";

        public const int NonceBytes = 32;
        public const int ProofBytes = 32;
        public const int PairingSecretBytes = 16;
        public const int DeviceSecretBytes = 32;
        public const int CodeSaltBytes = 16;
        public const int HttpNonceBytes = 16;
        public const int CodeLength = 8;
        public const string CodeAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        public const int CodeIterations = 100000;

        public const int MaxMessageBytesBeforeAuth = 4096;
        public const int MaxMessageBytes = 1048576;
        public const int MaxDocumentBytes = 65536;
        public const int BatchTargetBytes = 262144;
        public const int MaxDocumentsPerMessage = 50;
        public const int MaxPictureBytes = 2097152;
        public const int MaxWantedPictures = 200;
        public const int MaxPcAddresses = 4;
        public const int MaxPcAddressesInQr = 2;
        public const int MaxDeviceNameLength = 40;

        public const int StepTimeoutMs = 10000;
        public const int PingIntervalMs = 15000;
        public const int SilenceTimeoutMs = 45000;
        public const int AckTimeoutMs = 30000;
    }

    /// <summary>Close codes of the WebSocket (protocol 4.5).</summary>
    public static class LinkClose
    {
        public const int Normal = 1000;
        public const int BadMessage = 4400;
        public const int Refused = 4401;
        public const int VersionUnsupported = 4406;
        public const int Timeout = 4408;
        public const int Replaced = 4409;
        public const int Unpaired = 4410;
        public const int TooLarge = 4413;
        public const int Internal = 4500;
    }

    /// <summary>The <c>code</c> of an <c>error</c> message.</summary>
    public static class LinkErrors
    {
        public const string BadMessage = "bad-message";
        public const string VersionUnsupported = "version-unsupported";
        public const string PairingClosed = "pairing-closed";
        public const string CodeLocked = "code-locked";
        public const string BadProof = "bad-proof";
        public const string UnknownDevice = "unknown-device";
        public const string Timeout = "timeout";
        public const string TooLarge = "too-large";
        public const string Internal = "internal";
    }

    /// <summary>The <c>code</c> of a document in <c>sync.reject</c> (protocol 7.5).</summary>
    public static class RejectCodes
    {
        public const string Invalid = "invalid";
        public const string Limit = "limit";
        public const string IdMismatch = "id-mismatch";
        public const string Conflict = "conflict";
        public const string UnknownKind = "unknown-kind";
        public const string TooLarge = "too-large";
        public const string StorageFailed = "storage-failed";
    }

    /// <summary>Document ids such as <c>notes/bench</c> or <c>timer</c> (protocol 5.1).</summary>
    public static class DocumentIds
    {
        public const string ProfileKind = "profile";
        public const string NotesKind = "notes";
        public const string Timer = "timer";
        public const string Weather = "weather";
        public const string Prefs = "prefs";
        public const string ScanKind = "scan";

        /// <summary>The order documents are sent and applied in.</summary>
        static readonly string[] KindOrderList = { ProfileKind, NotesKind, Timer, Weather, Prefs, ScanKind };

        /// <summary>As the contract writes it.</summary>
        public const string IdPattern = @"^(?:(?:profile|notes|scan)/[A-Za-z0-9_-]{1,64}|timer|weather|prefs)$";

        // In .NET "$" also matches before a final line break, which "\z" does not.
        static readonly Regex Pattern = new Regex(
            IdPattern.Substring(0, IdPattern.Length - 1) + @"\z", RegexOptions.CultureInvariant);

        public static string Profile(string id) { return ProfileKind + "/" + id; }
        public static string Notes(string listId) { return NotesKind + "/" + listId; }
        public static string Scan(string id) { return ScanKind + "/" + id; }

        public static bool IsValid(string documentId) { return documentId != null && Pattern.IsMatch(documentId); }

        /// <summary>The kind, or null for an id this version does not know.</summary>
        public static string KindOf(string documentId)
        {
            if (!IsValid(documentId)) return null;
            int slash = documentId.IndexOf('/');
            return slash < 0 ? documentId : documentId.Substring(0, slash);
        }

        /// <summary>The part after the slash, which equals <c>id</c> in the body; empty when there is none.</summary>
        public static string PartOf(string documentId)
        {
            int slash = documentId == null ? -1 : documentId.IndexOf('/');
            return slash < 0 ? "" : documentId.Substring(slash + 1);
        }

        public static int OrderOf(string documentId)
        {
            int index = Array.IndexOf(KindOrderList, KindOf(documentId));
            return index < 0 ? KindOrderList.Length : index;
        }

        /// <summary>By kind, then by id (protocol 7.3).</summary>
        public static int Compare(string a, string b)
        {
            int byKind = OrderOf(a).CompareTo(OrderOf(b));
            return byKind != 0 ? byKind : string.CompareOrdinal(a, b);
        }
    }

    /// <summary>One entry of <c>sync.docs</c>: a body, or a tombstone.</summary>
    public sealed class LinkDocument
    {
        public string Id { get; set; } = "";
        public Revision Rev { get; set; }

        /// <summary>Null for a tombstone. Parse it only with <see cref="LinkMessages.TryParseObject"/>.</summary>
        public JObject Body { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Deleted { get; set; }

        [JsonIgnore]
        public string Kind { get { return DocumentIds.KindOf(Id); } }
    }
}
