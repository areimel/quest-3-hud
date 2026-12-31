using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>One WebSocket message (protocol section 9).</summary>
    public abstract class LinkMessage
    {
        public string Type { get; }

        /// <summary>When it came in (UTC ms); 0 for one made here. Not part of the message.</summary>
        public long ReceivedMs { get; set; }

        protected LinkMessage(string type) { Type = type; }
    }

    public sealed class HelloMessage : LinkMessage
    {
        public HelloMessage() : base("hello") { }
        public int ProtocolMin { get; set; } = LinkProtocol.MinVersion;
        public int ProtocolMax { get; set; } = LinkProtocol.Version;
        public string Mode { get; set; }
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public string AppVersion { get; set; }
        public string Nonce { get; set; }
    }

    public sealed class ChallengeMessage : LinkMessage
    {
        public ChallengeMessage() : base("challenge") { }
        public int Protocol { get; set; }
        /// <summary>"pc" or "phone"; null when absent, as a PC of an earlier build leaves it.</summary>
        public string Kind { get; set; }
        /// <summary><see cref="Kind"/> read; a PC when it cannot be.</summary>
        [JsonIgnore]
        public PeerKind Peer
        {
            get
            {
                PeerKind peer;
                PeerKinds.TryRead(Kind, out peer);
                return peer;
            }
        }
        public string PcId { get; set; }
        public string PcName { get; set; }
        public string Nonce { get; set; }
        /// <summary>Only in pair-code; null otherwise. The reader cannot know the mode, so check it.</summary>
        public string CodeSalt { get; set; }
    }

    public sealed class AuthMessage : LinkMessage
    {
        public AuthMessage() : base("auth") { }
        public string Proof { get; set; }
    }

    public sealed class WelcomeMessage : LinkMessage
    {
        public WelcomeMessage() : base("welcome") { }
        public string Proof { get; set; }
        public List<string> Addresses { get; set; } = new List<string>();
        public int Port { get; set; }
        public string AppVersion { get; set; }
        /// <summary>The document kinds the server holds; null when absent, which means all.</summary>
        public List<string> DocKinds { get; set; }
    }

    public sealed class PingMessage : LinkMessage
    {
        public PingMessage() : base("ping") { }
        public long SentMs { get; set; }
        /// <summary>The headset's link time at <see cref="SentMs"/>, told to a phone while a PC sets it.</summary>
        public long? LinkMs { get; set; }
    }

    public sealed class PongMessage : LinkMessage
    {
        public PongMessage() : base("pong") { }
        public long SentMs { get; set; }
        public long PcMs { get; set; }
    }

    public sealed class ManifestMessage : LinkMessage
    {
        public ManifestMessage() : base("sync.manifest") { }
        public Dictionary<string, Revision> Docs { get; set; } = new Dictionary<string, Revision>();
    }

    public sealed class DocsMessage : LinkMessage
    {
        public DocsMessage() : base("sync.docs") { }
        public int Seq { get; set; }
        public List<LinkDocument> Docs { get; set; } = new List<LinkDocument>();
    }

    public sealed class DoneMessage : LinkMessage
    {
        public DoneMessage() : base("sync.done") { }
        public int Count { get; set; }
    }

    public sealed class RejectedDocument
    {
        public string Id { get; set; }
        public Revision Rev { get; set; }
        public string Code { get; set; }
        /// <summary>For the log; must not quote content.</summary>
        public string Message { get; set; }
    }

    public sealed class RejectMessage : LinkMessage
    {
        public RejectMessage() : base("sync.reject") { }
        public int Seq { get; set; }
        public List<RejectedDocument> Docs { get; set; } = new List<RejectedDocument>();
    }

    public sealed class AckMessage : LinkMessage
    {
        public AckMessage() : base("sync.ack") { }
        public int Seq { get; set; }
    }

    public sealed class PicturesWantMessage : LinkMessage
    {
        public PicturesWantMessage() : base("pictures.want") { }
        public List<string> Ids { get; set; } = new List<string>();
    }

    public sealed class UnpairMessage : LinkMessage
    {
        public UnpairMessage() : base("unpair") { }
    }

    public sealed class ErrorMessage : LinkMessage
    {
        public ErrorMessage() : base("error") { }
        public string Code { get; set; }
        public string Message { get; set; }
        public int? AttemptsLeft { get; set; }
        public int? ProtocolMin { get; set; }
        public int? ProtocolMax { get; set; }
    }

    /// <summary>Which sensor groups the headset wants from the phone; it replaces the request before.</summary>
    public sealed class SensorsSubMessage : LinkMessage
    {
        public SensorsSubMessage() : base("sensors.sub") { }
        public List<string> Groups { get; set; } = new List<string>();
        /// <summary>"live" or "slow"; null when absent, which means "live".</summary>
        public string LocationRate { get; set; }
    }

    /// <summary>
    /// Readings from the phone. The link does not look inside, so that a reading it cannot use is
    /// dropped by whoever parses it and does not end the link. The headset never sends it.
    /// </summary>
    public sealed class SensorsDataMessage : LinkMessage
    {
        public SensorsDataMessage() : base("sensors.data") { }
        /// <summary>The whole message as read. It holds the wearer's location: never log it.</summary>
        [JsonIgnore]
        public JObject Body { get; set; }
    }

    /// <summary>The wearer pressed Align on the phone. Left unread like <see cref="SensorsDataMessage"/>.</summary>
    public sealed class SensorsAlignMessage : LinkMessage
    {
        public SensorsAlignMessage() : base("sensors.align") { }
        /// <summary>The whole message as read.</summary>
        [JsonIgnore]
        public JObject Body { get; set; }
    }
}
