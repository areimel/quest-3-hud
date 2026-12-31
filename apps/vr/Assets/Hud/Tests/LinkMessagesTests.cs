using System;
using System.Collections.Generic;
using System.Text;
using Hud.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class LinkMessagesTests
    {
        const string DateLike = "2026-12-30T10:00:00Z";
        const string Rev = "{\"t\":5,\"d\":\"pc_ffeeddccbbaa9988\"}";

        static T Read<T>(string text) where T : LinkMessage
        {
            LinkMessage message;
            Assert.AreEqual(LinkRead.Ok, LinkMessages.Read(text, out message));
            return (T)message;
        }

        [Test]
        public void TextThatLooksLikeADateStaysText()
        {
            var sent = new DocsMessage { Seq = 3 };
            JObject body;
            Assert.IsTrue(LinkMessages.TryParseObject("{\"text\":\"" + DateLike + "\",\"Mixed Case\":1}", out body));
            sent.Docs.Add(new LinkDocument { Id = "notes/bench", Rev = new Revision(5, "pc_ffeeddccbbaa9988"), Body = body });
            sent.Docs.Add(new LinkDocument { Id = "scan/a1", Rev = new Revision(6, "pc_ffeeddccbbaa9988"), Deleted = true });

            string wire = LinkMessages.Write(sent);
            StringAssert.DoesNotContain("\n", wire);
            StringAssert.Contains("\"type\":\"sync.docs\"", wire);
            StringAssert.DoesNotContain("\"deleted\":false", wire);
            StringAssert.DoesNotContain("\"kind\"", wire);

            var read = Read<DocsMessage>(wire);
            Assert.AreEqual(3, read.Seq);
            Assert.AreEqual(JTokenType.String, read.Docs[0].Body["text"].Type);
            Assert.AreEqual(DateLike, (string)read.Docs[0].Body["text"]);
            Assert.IsNotNull(read.Docs[0].Body["Mixed Case"]);
            Assert.IsTrue(read.Docs[1].Deleted);
            Assert.IsNull(read.Docs[1].Body);
        }

        [Test]
        public void ManifestKeysAreKeptAsTheyAre()
        {
            var sent = new ManifestMessage();
            sent.Docs["scan/AbC"] = new Revision(0, "hs_0011223344556677");
            var read = Read<ManifestMessage>(LinkMessages.Write(sent));
            Assert.AreEqual(sent.Docs["scan/AbC"], read.Docs["scan/AbC"]);
        }

        [Test]
        public void OptionalFieldsAreLeftOut()
        {
            var challenge = new ChallengeMessage
            {
                Protocol = 1, PcId = "pc_ffeeddccbbaa9988", PcName = "PC", Nonce = LinkProof.Base64Url(new byte[32])
            };
            string wire = LinkMessages.Write(challenge);
            StringAssert.DoesNotContain("codeSalt", wire);
            Assert.IsNull(Read<ChallengeMessage>(wire).CodeSalt);
            Assert.IsNull(Read<ErrorMessage>("{\"type\":\"error\",\"code\":\"internal\",\"message\":\"x\"}").AttemptsLeft);
        }

        static ChallengeMessage Challenge(string pcId, string kind)
        {
            return new ChallengeMessage
            {
                Protocol = 1, PcId = pcId, PcName = "x", Nonce = LinkProof.Base64Url(new byte[32]), Kind = kind
            };
        }

        [Test]
        public void ThePhonesFieldsAreLeftOutOrReadBack()
        {
            string wire = LinkMessages.Write(Challenge("pc_ffeeddccbbaa9988", null));
            StringAssert.DoesNotContain("kind", wire);
            StringAssert.DoesNotContain("peer", wire);
            Assert.AreEqual(PeerKind.Pc, Read<ChallengeMessage>(wire).Peer);
            var phone = Read<ChallengeMessage>(LinkMessages.Write(Challenge("ph_ffeeddccbbaa9988", "phone")));
            Assert.AreEqual("phone", phone.Kind);
            Assert.AreEqual(PeerKind.Phone, phone.Peer);

            var welcome = new WelcomeMessage
            {
                Proof = LinkProof.Base64Url(new byte[32]), Addresses = new List<string> { "192.168.1.2" }, Port = 47800,
                AppVersion = "1"
            };
            wire = LinkMessages.Write(welcome);
            StringAssert.DoesNotContain("docKinds", wire);
            Assert.IsNull(Read<WelcomeMessage>(wire).DocKinds);
            welcome.DocKinds = new List<string>();
            Assert.IsEmpty(Read<WelcomeMessage>(LinkMessages.Write(welcome)).DocKinds);
            welcome.DocKinds = new List<string> { "notes", "notes", "later" };
            CollectionAssert.AreEqual(welcome.DocKinds, Read<WelcomeMessage>(LinkMessages.Write(welcome)).DocKinds);

            wire = LinkMessages.Write(new PingMessage { SentMs = 1 });
            StringAssert.DoesNotContain("linkMs", wire);
            Assert.IsNull(Read<PingMessage>(wire).LinkMs);
            Assert.AreEqual(0, Read<PingMessage>(LinkMessages.Write(new PingMessage { SentMs = 1, LinkMs = 0 })).LinkMs);
        }

        [TestCase("pc_ffeeddccbbaa9988", "phone")]
        [TestCase("ph_ffeeddccbbaa9988", "pc")]
        [TestCase("ph_ffeeddccbbaa9988", null)]
        [TestCase("ph_ffeeddccbbaa9988", "tablet")]
        [TestCase("hs_0011223344556677", null)]
        public void AKindMustFitTheId(string pcId, string kind)
        {
            LinkMessage message;
            Assert.AreEqual(LinkRead.Bad, LinkMessages.Read(LinkMessages.Write(Challenge(pcId, kind)), out message));
        }

        [Test]
        public void ReadingsAreNotLookedInto()
        {
            var data = Read<SensorsDataMessage>("{\"type\":\"sensors.data\",\"v\":\"two\",\"location\":[1],\"at\":\""
                + DateLike + "\"}");
            Assert.AreEqual("two", (string)data.Body["v"]);
            Assert.AreEqual(JTokenType.Array, data.Body["location"].Type);
            Assert.AreEqual(JTokenType.String, data.Body["at"].Type);
            Assert.AreEqual("sensors.align", (string)Read<SensorsAlignMessage>("{\"type\":\"sensors.align\"}").Body["type"]);
        }

        [Test]
        public void APhonesRevisionsAreRead()
        {
            var sent = new ManifestMessage();
            sent.Docs["timer"] = new Revision(5, "ph_ffeeddccbbaa9988");
            Assert.AreEqual(sent.Docs["timer"], Read<ManifestMessage>(LinkMessages.Write(sent)).Docs["timer"]);
        }

        [Test]
        public void UnknownFieldsAreIgnored()
        {
            Assert.AreEqual(9, Read<PongMessage>("{\"type\":\"pong\",\"sentMs\":9,\"pcMs\":10,\"extra\":[1]}").SentMs);
        }

        [TestCase("not json")]
        [TestCase("[1]")]
        [TestCase("{}")]
        [TestCase("{\"type\":\"unpair\"}{}")]
        [TestCase("{\"type\":\"ping\"}")]
        [TestCase("{\"type\":\"ping\",\"sentMs\":\"1\"}")]
        [TestCase("{\"type\":\"ping\",\"sentMs\":1.5}")]
        [TestCase("{\"type\":\"ping\",\"sentMs\":99999999999999999999}")]
        [TestCase("{\"type\":\"auth\",\"proof\":\"AAAA\"}")]
        [TestCase("{\"type\":\"sync.docs\",\"seq\":1,\"docs\":[{\"id\":\"timer\",\"rev\":" + Rev + "}]}")]
        [TestCase("{\"type\":\"sync.docs\",\"seq\":1,\"docs\":[{\"id\":\"timer\",\"rev\":" + Rev + ",\"body\":{},\"deleted\":true}]}")]
        [TestCase("{\"type\":\"sync.manifest\",\"docs\":{\"timer\":{\"t\":-1,\"d\":\"\"}}}")]
        [TestCase("{\"type\":\"pictures.want\",\"ids\":[\"../x\"]}")]
        public void BrokenMessagesAreBad(string text)
        {
            LinkMessage message;
            Assert.AreEqual(LinkRead.Bad, LinkMessages.Read(text, out message));
            Assert.IsNull(message);
        }

        [Test]
        public void AnUnknownTypeIsNotAnError()
        {
            LinkMessage message;
            Assert.AreEqual(LinkRead.UnknownType, LinkMessages.Read("{\"type\":\"sync.later\"}", out message));
        }

        /// <summary>How messages were written before: indented, parsed again, then written compact.</summary>
        static string WrittenInThreePasses(LinkMessage message)
        {
            JObject json;
            Assert.IsTrue(LinkMessages.TryParseObject(HudJson.Write<LinkMessage>(message), out json));
            return json.ToString(Formatting.None);
        }

        /// <summary>Values whose text could differ between one pass and three.</summary>
        static JObject AwkwardBody()
        {
            return new JObject
            {
                ["Mixed Case"] = "\"quoted\" \\ / \n \t \u0001 \u2028 <a&b> é € 😀",
                ["date"] = DateLike,
                ["when"] = new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc),
                ["nothing"] = JValue.CreateNull(),
                ["flags"] = new JArray(true, false),
                ["empty"] = new JObject(),
                ["whole"] = long.MaxValue,
                ["floats"] = new JArray(0f, -0f, 1f, 0.1f, 0.87f, 1f / 3f, 1e-7f, 1e7f, 123456789f, 1e16f,
                    float.MaxValue, float.Epsilon, float.NaN, float.PositiveInfinity),
                ["doubles"] = new JArray(0.1, 2.0, 1e-7, 1e21)
            };
        }

        static IEnumerable<LinkMessage> OneOfEachType()
        {
            var rev = new Revision(5, "pc_ffeeddccbbaa9988");
            var manifest = new ManifestMessage();
            manifest.Docs["scan/AbC"] = rev;
            var docs = new DocsMessage { Seq = 3 };
            docs.Docs.Add(new LinkDocument { Id = "notes/bench", Rev = rev, Body = AwkwardBody() });
            docs.Docs.Add(new LinkDocument { Id = "scan/a1", Rev = rev, Deleted = true });
            var reject = new RejectMessage { Seq = 4 };
            reject.Docs.Add(new RejectedDocument { Id = "timer", Rev = rev, Code = RejectCodes.Invalid, Message = "no" });

            return new LinkMessage[]
            {
                new HelloMessage { Mode = "session", DeviceId = "hs_0011223344556677", DeviceName = "Quest é" },
                new ChallengeMessage { Protocol = 1, PcName = "PC" },
                new ChallengeMessage { Protocol = 1, CodeSalt = "salt" },
                new AuthMessage { Proof = "proof" },
                new WelcomeMessage { Proof = "proof", Addresses = new List<string> { "192.168.1.2" }, Port = 8787 },
                new PingMessage { SentMs = -9007199254740991L },
                new PongMessage { SentMs = 9, PcMs = 9007199254740991L },
                manifest,
                docs,
                new DoneMessage { Count = 2 },
                reject,
                new AckMessage { Seq = 4 },
                new PicturesWantMessage { Ids = new List<string> { "a1" } },
                new UnpairMessage(),
                new ErrorMessage { Code = "internal", Message = "x" },
                new ErrorMessage { Code = "busy", Message = "x", AttemptsLeft = 0, ProtocolMin = 1, ProtocolMax = 2 },
                new ChallengeMessage { Protocol = 1, PcName = "Phone", Kind = "phone" },
                new WelcomeMessage { Proof = "proof", Port = 47800, DocKinds = new List<string> { "notes" } },
                new PingMessage { SentMs = 1, LinkMs = 2 },
                new SensorsSubMessage { Groups = new List<string> { "location" }, LocationRate = "slow" }
            };
        }

        [Test]
        public void EveryMessageIsWrittenAsBefore()
        {
            foreach (LinkMessage message in OneOfEachType())
                Assert.AreEqual(WrittenInThreePasses(message), LinkMessages.Write(message), message.Type);
        }

        [Test]
        public void ABodyIsMeasuredAsItIsWritten()
        {
            JObject body = AwkwardBody();
            body["halves"] = "\uD800 \uDC00 \uD800";
            var sent = new DocsMessage { Seq = 1 };
            sent.Docs.Add(new LinkDocument { Id = "timer", Rev = new Revision(1, "pc_ffeeddccbbaa9988"), Body = body });

            int withBody = Encoding.UTF8.GetByteCount(LinkMessages.Write(sent));
            sent.Docs[0].Body = new JObject();
            int withEmptyBody = Encoding.UTF8.GetByteCount(LinkMessages.Write(sent));
            Assert.AreEqual(withBody - withEmptyBody + "{}".Length, LinkWire.BodyBytes(body));
        }

        [Test]
        public void DocumentIdsSortByKindThenId()
        {
            Assert.AreEqual("notes", DocumentIds.KindOf("notes/bench"));
            Assert.AreEqual("bench", DocumentIds.PartOf("notes/bench"));
            Assert.IsNull(DocumentIds.KindOf("notes/"));
            Assert.IsNull(DocumentIds.KindOf("timer\n"));
            Assert.Less(DocumentIds.Compare("profile/z", "notes/a"), 0);
            Assert.Less(DocumentIds.Compare("notes/a", "notes/b"), 0);
            Assert.Less(DocumentIds.Compare("prefs", "scan/a"), 0);
        }
    }
}
