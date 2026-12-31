using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Handshake, clock, time limits and reconnecting, against a scripted PC.</summary>
    public sealed class LinkClientTests
    {
        const long StartUtc = 1798675200000;
        const string First = "192.168.1.20", Second = "10.0.0.5";

        FakePc pc;
        LinkConnector link;
        long now;
        LinkWelcome welcome;
        int ready;
        List<LinkEnd> ends;
        List<LinkMessage> received;

        [SetUp]
        public void SetUp()
        {
            now = 0;
            ready = 0;
            welcome = null;
            ends = new List<LinkEnd>();
            received = new List<LinkMessage>();
            pc = new FakePc { Clock = () => StartUtc + now };
            link = new LinkConnector(pc.Create, "Quest 3", "0.1.0", (code, salt) => Task.FromResult(pc.Secret));
            link.Welcomed += w => welcome = w;
            link.Ready += () => ready++;
            link.Received += received.Add;
            link.Ended += ends.Add;
        }

        LinkTarget Target(string mode, params string[] addresses)
        {
            return new LinkTarget
            {
                Who = new LinkCredentials
                {
                    Mode = mode, DeviceId = FakePc.Headset, PcId = mode == LinkModes.PairCode ? "" : FakePc.Id,
                    Secret = mode == LinkModes.PairCode ? null : pc.Secret, Code = "7K3M9QXT"
                },
                Addresses = addresses.ToList(), Port = 47800, Once = mode != LinkModes.Resume
            };
        }

        void Run(long ms, long step = 10)
        {
            for (long end = now + ms; now < end; now += step) link.Tick(now, StartUtc + now);
        }

        [TestCase(LinkModes.PairQr)]
        [TestCase(LinkModes.PairCode)]
        [TestCase(LinkModes.Resume)]
        public void ConnectsInEveryMode(string mode)
        {
            pc.ClockAheadMs = 7000;
            link.Start(Target(mode, First));
            Run(500);

            Assert.AreEqual(ConnectorState.Linked, link.State);
            Assert.AreEqual(1, ready);
            Assert.AreEqual(FakePc.Id, welcome.PcId);
            Assert.AreEqual("Workshop PC", welcome.PcName);
            Assert.AreEqual(First, welcome.Address);
            Assert.AreEqual(7000, link.OffsetMs, 20);
            Assert.AreEqual(LinkClock.Samples, pc.Got.OfType<PingMessage>().Count());
            Assert.AreEqual(mode == LinkModes.Resume, welcome.DeviceSecret.SequenceEqual(pc.Secret),
                "only pairing makes a new device secret");
            Assert.IsEmpty(ends);
        }

        [Test]
        public void HandshakeMatchesTheVectors()
        {
            string path = Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "packages", "schema", "vectors",
                "handshake.json");
            JObject vectors;
            Assert.IsTrue(LinkMessages.TryParseObject(File.ReadAllText(path), out vectors));
            foreach (JToken c in (JArray)vectors["handshakes"])
            {
                JToken input = c["input"], expected = c["expected"];
                // This headset offers version 1 only; LinkVectorTests covers the other transcripts.
                if ((int)input["protocolMax"] != LinkProtocol.Version) continue;
                var mode = (string)input["mode"];
                string name = (string)c["name"];
                PeerKind peer;
                Assert.IsTrue(PeerKinds.TryOfId((string)input["pcId"], out peer), name);
                var handshake = new LinkHandshake(new LinkCredentials
                {
                    Mode = mode, DeviceId = (string)input["deviceId"], PcId = (string)input["pcId"], Code = (string)input["code"],
                    Peer = peer,
                    Secret = mode == LinkModes.PairCode ? null : FromHex((string)expected["ikmHex"])
                }, (code, salt) => Task.FromResult(LinkProof.CodeKey(code, salt)), FromHex((string)input["headsetNonce"]["hex"]));

                Assert.AreEqual((string)input["headsetNonce"]["base64url"], handshake.Hello("a", "b").Nonce, name);
                Assert.IsNull(handshake.OnChallenge(new ChallengeMessage
                {
                    Protocol = (int)input["protocol"], PcId = (string)input["pcId"], PcName = "x",
                    Nonce = (string)input["pcNonce"]["base64url"],
                    CodeSalt = input["codeSalt"] == null ? null : (string)input["codeSalt"]["base64url"]
                }), name);
                LinkEnd end;
                Assert.AreEqual((string)expected["headsetProof"], handshake.TryAuth(out end).Proof, name);
                Assert.IsNull(handshake.OnWelcome(new WelcomeMessage { Proof = (string)expected["headsetProof"] }), name);
                LinkWelcome proven = handshake.OnWelcome(new WelcomeMessage { Proof = (string)expected["pcProof"] });
                Assert.AreEqual((string)expected["deviceSecretHex"], LinkProof.Hex(proven.DeviceSecret), name);
            }
        }

        static byte[] FromHex(string hex)
        {
            return Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        }

        [TestCase(LinkErrors.PairingClosed)]
        [TestCase(LinkErrors.CodeLocked)]
        [TestCase(LinkErrors.BadProof)]
        [TestCase(LinkErrors.VersionUnsupported)]
        public void PairingStopsWhenThePcRefuses(string code)
        {
            pc.RefuseWith = code;
            link.Start(Target(LinkModes.PairQr, First, Second));
            Run(60000, 100);
            Assert.AreEqual(ConnectorState.Stopped, link.State);
            Assert.AreEqual(1, pc.Dialled.Count);
            Assert.AreEqual(LinkEndKind.Refused, ends.Single().Kind);
        }

        [Test]
        public void AWrongSecretIsRefused()
        {
            LinkTarget target = Target(LinkModes.PairQr, First);
            target.Who.Secret = LinkProof.RandomBytes(16);
            link.Start(target);
            Run(500);
            Assert.AreEqual("That code did not work.", ends.Single().Message);
            Assert.IsNull(welcome);
        }

        [Test]
        public void AnotherPcOrAFalseProofIsNotTrusted()
        {
            pc.PcId = "pc_0000000000000000";
            link.Start(Target(LinkModes.PairQr, First));
            Run(200);
            Assert.AreEqual(LinkEndKind.WrongPc, ends.Single().Kind);
            Assert.AreEqual(1, pc.Got.Count, "nothing is said after hello");

            pc.PcId = FakePc.Id;
            pc.LiesInWelcome = true;
            link.Start(Target(LinkModes.PairQr, First));
            Run(200);
            Assert.AreEqual(LinkEndKind.WrongPc, ends[1].Kind);
            Assert.IsNull(welcome);
        }

        [Test]
        public void TriesEachAddressForThreeSeconds()
        {
            pc.Silent = true;
            link.Start(Target(LinkModes.PairQr, First, Second));
            Run(2900);
            CollectionAssert.AreEqual(new[] { First }, pc.Dialled);
            Run(3200);
            CollectionAssert.AreEqual(new[] { First, Second }, pc.Dialled);
            Assert.AreEqual(ConnectorState.Stopped, link.State);
            Assert.AreEqual("Could not reach the PC.", ends.Single().Message);
        }

        [Test]
        public void ReconnectsWithGrowingDelays()
        {
            pc.Trouble[First] = "SocketException ConnectionRefused";
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            Assert.AreEqual(1, pc.Dialled.Count);
            Run(1000);
            Assert.AreEqual(2, pc.Dialled.Count, "after 1 s");
            Run(1000);
            Assert.AreEqual(2, pc.Dialled.Count);
            Run(1000);
            Assert.AreEqual(3, pc.Dialled.Count, "2 s later");
            Run(120000, 100);
            Assert.AreEqual(ConnectorState.Waiting, link.State);
            Assert.That(pc.Dialled.Count, Is.InRange(7, 9), "every 30 s in the end");

            pc.Trouble.Clear();
            link.RetryNow();
            Run(500);
            Assert.AreEqual(ConnectorState.Linked, link.State);
        }

        [Test]
        public void ARefusedResumeTriesTheOtherAddressAndThenStops()
        {
            pc.RefuseWith = LinkErrors.UnknownDevice;
            link.Start(Target(LinkModes.Resume, First, Second));
            Run(60000, 100);
            CollectionAssert.AreEqual(new[] { First, Second }, pc.Dialled);
            Assert.AreEqual(ConnectorState.Stopped, link.State);
            Assert.AreEqual("The PC no longer knows this headset. Pair again.", ends.Single().Message);
        }

        [Test]
        public void ASocketClassThatFailsIsReplacedAtOnce()
        {
            pc.Trouble[First] = "PlatformNotSupportedException";
            link.Start(Target(LinkModes.PairQr, First));
            link.Tick(now, StartUtc);
            pc.Trouble.Clear();
            Run(500);
            CollectionAssert.AreEqual(new[] { true, false }, pc.Sockets);
            Assert.IsTrue(link.UsesFallback);
            Assert.AreEqual(ConnectorState.Linked, link.State);
        }

        [Test]
        public void PingsEvery15SecondsAndGivesUpAfter45OfSilence()
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            int before = pc.Got.OfType<PingMessage>().Count();
            Run(30500, 100);
            Assert.AreEqual(before + 2, pc.Got.OfType<PingMessage>().Count());

            FakeTransport used = pc.Link;
            pc.AnswersPings = false;
            Run(46000, 100);
            Assert.AreEqual(LinkClose.Timeout, used.ClosedWith);
            Assert.AreEqual(LinkErrors.Timeout, pc.Last<ErrorMessage>().Code);
            Assert.AreEqual(LinkEndKind.Lost, ends[0].Kind);
        }

        [Test]
        public void ASilentStepEndsAfterTenSeconds()
        {
            pc.AnswersPings = false;
            link.Start(Target(LinkModes.Resume, First));
            Run(9000, 100);
            Assert.IsEmpty(ends);
            Run(1500, 100);
            Assert.AreEqual(LinkErrors.Timeout, ends[0].Detail);
        }

        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"type\":\"sync.ack\"}")]
        public void AnUnreadableMessageEndsTheLink(string text)
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            FakeTransport used = pc.Link;
            used.Say(text);
            Run(50);
            Assert.AreEqual(LinkClose.BadMessage, used.ClosedWith);
            Assert.AreEqual(ConnectorState.Waiting, link.State);
        }

        [Test]
        public void AnUnknownTypeIsIgnoredAndTheRestIsPassedOn()
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            pc.Link.Say("{\"type\":\"chat\"}");
            pc.Say(new AckMessage { Seq = 3 });
            Run(50);
            Assert.AreEqual(3, ((AckMessage)received.Single()).Seq);
            Assert.AreEqual(ConnectorState.Linked, link.State);
        }

        [Test]
        public void OneMessageOfDocumentsIsPassedOnATick()
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            for (int seq = 1; seq <= 2; seq++)
            {
                var docs = new DocsMessage { Seq = seq };
                docs.Docs.Add(new LinkDocument { Id = "notes/a", Rev = new Revision(StartUtc, FakePc.Id), Deleted = true });
                pc.Say(docs);
            }
            link.Tick(now, StartUtc + now);
            Assert.AreEqual(1, received.Count);
            link.Tick(now, StartUtc + now);
            Assert.AreEqual(2, received.Count);
        }

        [Test]
        public void AMessageThatRepeatsAnIdEndsTheLink()
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            FakeTransport used = pc.Link;
            var docs = new DocsMessage { Seq = 1 };
            foreach (string id in new[] { "notes/a", "notes/A" })
                docs.Docs.Add(new LinkDocument { Id = id, Rev = new Revision(StartUtc, FakePc.Id), Deleted = true });
            pc.Say(docs);
            Run(50);
            Assert.AreEqual(LinkClose.BadMessage, used.ClosedWith);
            Assert.IsEmpty(received);
        }

        [TestCase(LinkClose.Replaced)]
        [TestCase(LinkClose.Unpaired)]
        public void SomeCloseCodesEndTheRetries(int code)
        {
            link.Start(Target(LinkModes.Resume, First));
            Run(500);
            pc.Link.End(code, null);
            Run(60000, 100);
            Assert.AreEqual(ConnectorState.Stopped, link.State);
            Assert.AreEqual(1, pc.Dialled.Count);
        }

        [Test]
        public void TheQuickestPingTellsTheClock()
        {
            var clock = new LinkClock();
            clock.Add(1000, 1400, 6000);
            clock.Add(2000, 2010, 7005);
            clock.Add(3000, 2900, 1);       // set back in between
            Assert.AreEqual(5000, clock.OffsetMs);
            Assert.IsFalse(clock.Measured);
        }
    }
}
