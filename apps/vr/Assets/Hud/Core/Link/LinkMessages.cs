using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    public enum LinkRead
    {
        Ok,
        /// <summary>
        /// A type this version does not know, or a sensors message that cannot be used: ignored after the
        /// handshake.
        /// </summary>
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
                    read = ReadChallenge(json, ref ok);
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
                    // No cap: the size limit before welcome covers it, and unknown kinds are for later versions.
                    if (Has(json, "docKinds")) welcome.DocKinds = Texts(json, "docKinds", int.MaxValue, ref ok);
                    read = welcome;
                    break;
                case "ping":
                    read = new PingMessage
                    {
                        SentMs = Long(json, "sentMs", ref ok),
                        LinkMs = Has(json, "linkMs") ? Number(json, "linkMs", 0, MaxInteger, ref ok) : (long?)null
                    };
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
                case "sensors.sub":
                    var sub = ReadSensorsSub(json);
                    if (sub == null) return LinkRead.UnknownType;
                    read = sub;
                    break;
                case "sensors.data":
                    read = new SensorsDataMessage { Body = json };
                    break;
                case "sensors.align":
                    read = new SensorsAlignMessage { Body = json };
                    break;
                default:
                    return LinkRead.UnknownType;
            }
            if (!ok) return LinkRead.Bad;
            message = read;
            return LinkRead.Ok;
        }

        static ChallengeMessage ReadChallenge(JObject json, ref bool ok)
        {
            string kind = Has(json, "kind") ? Text(json, "kind", ref ok) : null;
            PeerKind peer;
            if (!PeerKinds.TryRead(kind, out peer)) ok = false;
            return new ChallengeMessage
            {
                Protocol = Int(json, "protocol", ref ok), Kind = kind,
                PcId = Device(json, "pcId", PeerKinds.PrefixOf(peer), ref ok),
                PcName = Text(json, "pcName", ref ok), Nonce = Binary(json, "nonce", LinkProtocol.NonceBytes, ref ok),
                CodeSalt = Has(json, "codeSalt") ? Binary(json, "codeSalt", LinkProtocol.CodeSaltBytes, ref ok) : null
            };
        }

        /// <summary>Null when it cannot be used. Group names are not checked: new ones are ignored by the phone.</summary>
        static SensorsSubMessage ReadSensorsSub(JObject json)
        {
            bool ok = true;
            var sub = new SensorsSubMessage
            {
                Groups = Texts(json, "groups", int.MaxValue, ref ok),
                LocationRate = Has(json, "locationRate") ? Text(json, "locationRate", ref ok) : null
            };
            ok &= sub.LocationRate == null || sub.LocationRate == "live" || sub.LocationRate == "slow";
            return ok ? sub : null;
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
            if (!PeerKinds.IsDevice(d)) ok = false;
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
