namespace Hud.Core
{
    /// <summary>What to do with the text of a QR code the headset has just read.</summary>
    public enum PairCodeKind
    {
        /// <summary>No code, or one that was turned down a moment ago.</summary>
        Ignore,
        Pair,
        NotHudCode,
        OtherVersion,
        /// <summary>A good pairing code, but a PC's where a phone's is wanted or the other way round.</summary>
        WrongPeer
    }

    /// <summary>
    /// When pair mode may decode another frame, and what a decoded text means. Times are wall-clock
    /// milliseconds; a clock stepped backwards never holds anything up.
    /// </summary>
    public sealed class PairScanRules
    {
        public const long DecodeIntervalMs = 250;
        /// <summary>How long a code that was turned down is passed over.</summary>
        public const long IgnoreMs = 5000;
        /// <summary>A little longer, so the message does not blink while the same code stays in view.</summary>
        public const long MessageMs = IgnoreMs + 2 * DecodeIntervalMs;

        readonly PeerKind expected;
        bool decoded;
        long decodedAtMs;
        string rejected;
        long rejectedAtMs;

        /// <param name="expected">What is being paired.</param>
        public PairScanRules(PeerKind expected = PeerKind.Pc) { this.expected = expected; }

        public bool MayDecode(long nowMs)
        {
            return !decoded || !Within(decodedAtMs, nowMs, DecodeIntervalMs);
        }

        public void DecodeStarted(long nowMs)
        {
            decoded = true;
            decodedAtMs = nowMs;
        }

        /// <summary>Passes over this text for a while: not a pairing code, or pairing with it failed.</summary>
        public void Reject(string text, long nowMs)
        {
            rejected = text;
            rejectedAtMs = nowMs;
        }

        /// <summary>A text that is turned down here is remembered, so it is reported only once.</summary>
        public PairCodeKind Classify(string text, long nowMs)
        {
            if (string.IsNullOrEmpty(text)) return PairCodeKind.Ignore;
            if (text == rejected && Within(rejectedAtMs, nowMs, IgnoreMs)) return PairCodeKind.Ignore;

            PairingPayload payload;
            PairingParse parse = PairingPayload.TryParseUri(text, out payload);
            if (parse == PairingParse.Ok && payload.Peer == expected) return PairCodeKind.Pair;

            Reject(text, nowMs);
            if (parse == PairingParse.Ok) return PairCodeKind.WrongPeer;
            return parse == PairingParse.VersionUnsupported ? PairCodeKind.OtherVersion : PairCodeKind.NotHudCode;
        }

        /// <summary>True from <paramref name="sinceMs"/> until <paramref name="lengthMs"/> later.</summary>
        public static bool Within(long sinceMs, long nowMs, long lengthMs)
        {
            return nowMs >= sinceMs && nowMs - sinceMs < lengthMs;
        }
    }
}
