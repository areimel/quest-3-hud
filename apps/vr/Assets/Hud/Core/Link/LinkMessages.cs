using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>One WebSocket message (protocol section 9).</summary>
    public abstract class LinkMessage
    {
        public string Type { get; }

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
    }

    public sealed class PingMessage : LinkMessage
    {
        public PingMessage() : base("ping") { }
        public long SentMs { get; set; }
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

    public enum LinkRead
    {
        Ok,
        /// <summary>A type this version does not know: ignored after the handshake.</summary>
        UnknownType,
        /// <summary>Not JSON, or a field is missing or wrong: <c>bad-message</c>.</summary>
        Bad
    }

    /// <summary>Turns messages into wire text and back.</summary>
    public static class LinkMessages
    {
        const long MaxInteger = 9007199254740991L;    // 2^53 - 1

        /// <summary>Compact JSON with the property names and enum spelling of <see cref="HudJson"/>.</summary>
        public static string Write(LinkMessage message) { return LinkWire.Text(message); }

        /// <summary>
        /// Parses one JSON object, leaving text that looks like a date as text. Use it for anything read
        /// into a <see cref="JToken"/>, document bodies included.
        /// </summary>
        public static bool TryParseObject(string text, out JObject json)
        {
            json = null;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
                {
                    var token = JToken.ReadFrom(reader) as JObject;
                    while (reader.Read())
                        if (reader.TokenType != JsonToken.Comment) return false;
                    json = token;
                }
            }
            catch (JsonException) { return false; }    // the parser's message can quote content, so drop it
            return json != null;
        }

        public static LinkRead Read(string text, out LinkMessage message)
        {
            message = null;
            JObject json;
            if (!TryParseObject(text, out json)) return LinkRead.Bad;

            bool ok = true;
            string type = Text(json, "type", ref ok);
            if (!ok) return LinkRead.Bad;

            LinkMessage read;
            switch (type)
            {
                case "hello":
                    read = new HelloMessage
                    {
                        ProtocolMin = Int(json, "protocolMin", ref ok), ProtocolMax = Int(json, "protocolMax", ref ok),
                        Mode = Text(json, "mode", ref ok), DeviceId = Device(json, "deviceId", LinkProof.HeadsetPrefix, ref ok),
                        DeviceName = Text(json, "deviceName", ref ok), AppVersion = Text(json, "appVersion", ref ok),
                        Nonce = Binary(json, "nonce", LinkProtocol.NonceBytes, ref ok)
                    };
                    break;
                case "challenge":
                    read = new ChallengeMessage
                    {
                        Protocol = Int(json, "protocol", ref ok), PcId = Device(json, "pcId", LinkProof.PcPrefix, ref ok),
                        PcName = Text(json, "pcName", ref ok), Nonce = Binary(json, "nonce", LinkProtocol.NonceBytes, ref ok),
                        CodeSalt = Has(json, "codeSalt") ? Binary(json, "codeSalt", LinkProtocol.CodeSaltBytes, ref ok) : null
                    };
                    break;
                case "auth":
                    read = new AuthMessage { Proof = Binary(json, "proof", LinkProtocol.ProofBytes, ref ok) };
                    break;
                case "welcome":
                    var welcome = new WelcomeMessage
                    {
                        Proof = Binary(json, "proof", LinkProtocol.ProofBytes, ref ok),
                        Addresses = Texts(json, "addresses", LinkProtocol.MaxPcAddresses, ref ok),
                        Port = (int)Number(json, "port", 1, 65535, ref ok), AppVersion = Text(json, "appVersion", ref ok)
                    };
                    ok &= welcome.Addresses.Count > 0 && welcome.Addresses.TrueForAll(PairingPayload.IsLocalIPv4);
                    read = welcome;
                    break;
                case "ping":
                    read = new PingMessage { SentMs = Long(json, "sentMs", ref ok) };
                    break;
                case "pong":
                    read = new PongMessage { SentMs = Long(json, "sentMs", ref ok), PcMs = Long(json, "pcMs", ref ok) };
                    break;
                case "sync.manifest":
                    read = ReadManifest(json, ref ok);
                    break;
                case "sync.docs":
                    var docs = new DocsMessage { Seq = Int(json, "seq", ref ok) };
                    foreach (JObject item in Objects(json, "docs", ref ok)) docs.Docs.Add(ReadDocument(item, ref ok));
                    read = docs;
                    break;
                case "sync.done":
                    read = new DoneMessage { Count = Int(json, "count", ref ok) };
                    break;
                case "sync.reject":
                    var reject = new RejectMessage { Seq = Int(json, "seq", ref ok) };
                    foreach (JObject item in Objects(json, "docs", ref ok))
                        reject.Docs.Add(new RejectedDocument
                        {
                            Id = Text(item, "id", ref ok), Rev = Rev(item["rev"], ref ok),
                            Code = Text(item, "code", ref ok), Message = Text(item, "message", ref ok)
                        });
                    read = reject;
                    break;
                case "sync.ack":
                    read = new AckMessage { Seq = Int(json, "seq", ref ok) };
                    break;
                case "pictures.want":
                    var want = new PicturesWantMessage { Ids = Texts(json, "ids", LinkProtocol.MaxWantedPictures, ref ok) };
                    ok &= want.Ids.TrueForAll(id => DocumentIds.IsValid(DocumentIds.Scan(id)));
                    read = want;
                    break;
                case "unpair":
                    read = new UnpairMessage();
                    break;
                case "error":
                    read = new ErrorMessage
                    {
                        Code = Text(json, "code", ref ok), Message = Text(json, "message", ref ok),
                        AttemptsLeft = OptionalInt(json, "attemptsLeft", ref ok),
                        ProtocolMin = OptionalInt(json, "protocolMin", ref ok),
                        ProtocolMax = OptionalInt(json, "protocolMax", ref ok)
                    };
                    break;
                default:
                    return LinkRead.UnknownType;
            }
            if (!ok) return LinkRead.Bad;
            message = read;
            return LinkRead.Ok;
        }

        static ManifestMessage ReadManifest(JObject json, ref bool ok)
        {
            var manifest = new ManifestMessage();
            var docs = json["docs"] as JObject;
            if (docs == null) { ok = false; return manifest; }
            foreach (var pair in docs) manifest.Docs[pair.Key] = Rev(pair.Value, ref ok);
            return manifest;
        }

        /// <summary>Checks the envelope only; the body is validated when it is applied.</summary>
        static LinkDocument ReadDocument(JObject item, ref bool ok)
        {
            var document = new LinkDocument { Id = Text(item, "id", ref ok), Rev = Rev(item["rev"], ref ok) };
            if (Has(item, "deleted"))
            {
                if (item["deleted"].Type == JTokenType.Boolean) document.Deleted = (bool)item["deleted"];
                else ok = false;
            }
            if (Has(item, "body"))
            {
                document.Body = item["body"] as JObject;
                if (document.Body == null) ok = false;
            }
            if (document.Deleted == (document.Body != null)) ok = false;    // exactly one of the two
            return document;
        }

        // ---- Fields. Each clears ok when the field is missing or wrong; a null counts as missing.

        static bool Has(JObject json, string name)
        {
            JToken token = json[name];
            return token != null && token.Type != JTokenType.Null;
        }

        static string Text(JObject json, string name, ref bool ok)
        {
            JToken token = json[name];
            if (token != null && token.Type == JTokenType.String) return (string)token;
            ok = false;
            return "";
        }

        static long Number(JObject json, string name, long min, long max, ref bool ok)
        {
            var value = json[name] as JValue;
            // Anything too large for a long arrives as another type and is refused here.
            if (value != null && value.Value is long number && number >= min && number <= max) return number;
            ok = false;
            return 0;
        }

        static long Long(JObject json, string name, ref bool ok) { return Number(json, name, -MaxInteger, MaxInteger, ref ok); }

        static int Int(JObject json, string name, ref bool ok) { return (int)Number(json, name, 0, int.MaxValue, ref ok); }

        static int? OptionalInt(JObject json, string name, ref bool ok)
        {
            return Has(json, name) ? Int(json, name, ref ok) : (int?)null;
        }

        static string Binary(JObject json, string name, int length, ref bool ok)
        {
            string text = Text(json, name, ref ok);
            byte[] bytes;
            if (!LinkProof.TryBase64Url(text, length, out bytes)) ok = false;
            return text;
        }

        static string Device(JObject json, string name, string prefix, ref bool ok)
        {
            string id = Text(json, name, ref ok);
            if (!LinkProof.IsDeviceId(id, prefix)) ok = false;
            return id;
        }

        static Revision Rev(JToken token, ref bool ok)
        {
            var json = token as JObject;
            if (json == null) { ok = false; return null; }
            string d = Text(json, "d", ref ok);
            // As on the PC: a revision from no known kind of device makes the whole message bad.
            if (!LinkProof.IsDeviceId(d, LinkProof.HeadsetPrefix) && !LinkProof.IsDeviceId(d, LinkProof.PcPrefix)) ok = false;
            return new Revision(Number(json, "t", 0, Revision.MaxTime, ref ok), d);
        }

        static List<string> Texts(JObject json, string name, int max, ref bool ok)
        {
            var texts = new List<string>();
            var array = json[name] as JArray;
            if (array == null || array.Count > max) { ok = false; return texts; }
            foreach (JToken token in array)
                if (token.Type == JTokenType.String) texts.Add((string)token);
                else ok = false;
            return texts;
        }

        static List<JObject> Objects(JObject json, string name, ref bool ok)
        {
            var objects = new List<JObject>();
            var array = json[name] as JArray;
            if (array == null) { ok = false; return objects; }
            foreach (JToken token in array)
                if (token is JObject item) objects.Add(item);
                else ok = false;
            return objects;
        }
    }
}
