using Hud.Core;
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
