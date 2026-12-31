using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>What a link to a phone does beyond <see cref="LinkClientTests"/>, against a scripted phone.</summary>
    public sealed class LinkPhoneClientTests
    {
        const long StartUtc = 1798675200000;
        const string Saved = "192.168.1.30", Gateway = "192.168.43.1";

        FakePc phone;
        LinkConnector link;
        long now;
        LinkWelcome welcome;
        List<LinkEnd> ends;

        [SetUp]
        public void SetUp()
        {
            now = 0;
            welcome = null;
            ends = new List<LinkEnd>();
            phone = new FakePc
            {
                Kind = PeerKind.Phone, PcId = FakePc.PhoneId, DocKinds = PeerKinds.PhoneDocumentKinds.ToList(),
                Clock = () => StartUtc + now
            };
            link = new LinkConnector(phone.Create, "Quest 3", "0.1.0", (code, salt) => Task.FromResult(phone.Secret));
            link.Welcomed += w => welcome = w;
            link.Ended += ends.Add;
        }

        LinkTarget Target(string mode, PeerKind peer = PeerKind.Phone)
        {
            string id = peer == PeerKind.Phone ? FakePc.PhoneId : FakePc.Id;
            return new LinkTarget
            {
                Who = new LinkCredentials
                {
                    Mode = mode, DeviceId = FakePc.Headset, PcId = mode == LinkModes.PairCode ? "" : id, Peer = peer,
                    Secret = mode == LinkModes.PairCode ? null : phone.Secret, Code = "7K3M9QXT"
                },
                Addresses = new List<string> { Saved }, Port = 47800, Once = mode != LinkModes.Resume
            };
        }

        void Run(long ms, long step = 10)
        {
            for (long end = now + ms; now < end; now += step) link.Tick(now, StartUtc + now);
        }

        List<PingMessage> Pings() { return phone.Got.OfType<PingMessage>().ToList(); }

        [TestCase(LinkModes.PairQr)]
        [TestCase(LinkModes.PairCode)]
        [TestCase(LinkModes.Resume)]
        public void ConnectsToAPhoneInEveryMode(string mode)
        {
            link.Start(Target(mode));
            Run(500);

            Assert.AreEqual(ConnectorState.Linked, link.State);
            Assert.AreEqual(PeerKind.Phone, welcome.Peer);
            Assert.AreEqual(FakePc.PhoneId, welcome.PcId);
            CollectionAssert.AreEqual(PeerKinds.PhoneDocumentKinds, welcome.DocKinds);
            Assert.IsEmpty(ends);
        }

        [TestCase(PeerKind.Pc, PeerKind.Phone)]
        [TestCase(PeerKind.Phone, PeerKind.Pc)]
        public void ATypedCodeAnsweredByTheOtherKindSaysNoMore(PeerKind expected, PeerKind answering)
        {
            phone.Kind = answering;
            phone.PcId = answering == PeerKind.Phone ? FakePc.PhoneId : FakePc.Id;
            link.Start(Target(LinkModes.PairCode, expected));
            Run(500);

            Assert.AreEqual(PeerKinds.WrongKind(expected), ends.Single().Message);
            Assert.AreEqual(LinkEndKind.WrongPc, ends[0].Kind);
            Assert.AreEqual(1, phone.Got.Count, "nothing is said after hello");
            Assert.IsNull(welcome);
        }

        [Test]
        public void EveryPingCarriesTheLinkTimeWhenThereIsOne()
        {
            link.LinkMs = utcMs => utcMs + 250;
            link.Start(Target(LinkModes.Resume));
            Run(16000, 100);
            Assert.Greater(Pings().Count, LinkClock.Samples);
            foreach (PingMessage ping in Pings()) Assert.AreEqual(ping.SentMs + 250, ping.LinkMs);

            phone.Got.Clear();
            link.LinkMs = utcMs => null;      // reaches the client that is already up
            Run(16000, 100);
            Assert.IsNotEmpty(Pings());
            foreach (PingMessage ping in Pings()) Assert.IsNull(ping.LinkMs);
        }

        [Test]
        public void PingSoonDoesNotWaitForTheNextPing()
        {
            link.Start(Target(LinkModes.Resume));
            Run(500);
            int before = Pings().Count;

            link.PingSoon();
            Run(10);
            Assert.AreEqual(before + 1, Pings().Count);
            Run(100);
            Assert.AreEqual(before + 1, Pings().Count, "once");
        }

        [Test]
        public void TheLastResortIsTriedAfterTheSavedAddresses()
        {
            phone.Trouble[Saved] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume);
            int asked = 0;
            target.LastResort = () =>
            {
                asked++;
                return Gateway;
            };
            link.Start(target);
            Run(500);

            CollectionAssert.AreEqual(new[] { Saved, Gateway }, phone.Dialled);
            Assert.AreEqual(1, asked);
            Assert.AreEqual(Gateway, welcome.Address);
            CollectionAssert.AreEqual(new[] { Saved }, target.Addresses);
        }

        [Test]
        public void TheLastResortIsAskedOnceARound()
        {
            phone.Trouble[Saved] = phone.Trouble[Gateway] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume);
            int asked = 0;
            target.LastResort = () =>
            {
                asked++;
                return Gateway;
            };
            link.Start(target);
            Run(500);
            Assert.AreEqual(1, asked);
            Run(1000);
            Assert.AreEqual(2, asked);
            CollectionAssert.AreEqual(new[] { Saved, Gateway, Saved, Gateway }, phone.Dialled);
        }

        [TestCase("8.8.8.8")]
        [TestCase(null)]
        [TestCase(Saved)]
        [TestCase("throws")]
        public void AUselessLastResortIsNotTried(string answer)
        {
            phone.Trouble[Saved] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.PairQr);
            target.LastResort = () =>
            {
                if (answer == "throws") throw new InvalidOperationException();
                return answer;
            };
            link.Start(target);
            Run(500);

            CollectionAssert.AreEqual(new[] { Saved }, phone.Dialled);
            Assert.AreEqual(ConnectorState.Stopped, link.State);
        }

        [Test]
        public void AnUnreachablePhoneIsWordedAsOne()
        {
            phone.Trouble[Saved] = "SocketException ConnectionRefused";
            link.Start(Target(LinkModes.PairQr));
            Run(500);
            Assert.AreEqual("Could not reach the phone. Turn sharing on there, or pair again.", ends.Single().Message);
        }

        [TestCase(LinkErrors.UnknownDevice, "The phone no longer knows this headset. Pair again.")]
        [TestCase(LinkErrors.VersionUnsupported, "Update the app on the phone or the headset.")]
        public void APhonesRefusalIsWordedAsOne(string code, string sentence)
        {
            phone.RefuseWith = code;
            link.Start(Target(LinkModes.Resume));
            Run(500);
            Assert.AreEqual(sentence, ends.Single().Message);
            Assert.AreEqual(ConnectorState.Waiting, link.State, "no proof yet, so it keeps trying");
        }

        [Test]
        public void AStrangersRefusalDoesNotStopTheRetries()
        {
            phone.Refusing[Saved] = LinkErrors.UnknownDevice;
            phone.Trouble[Gateway] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume);
            target.LastResort = () => Gateway;
            link.Start(target);
            Run(500);
            Assert.AreEqual(ConnectorState.Waiting, link.State);
            Assert.AreEqual(LinkEndKind.Refused, ends.Single().Kind);

            phone.Trouble.Remove(Gateway);     // the phone starts sharing
            Run(1000);
            Assert.AreEqual(ConnectorState.Linked, link.State);
            Assert.AreEqual(Gateway, welcome.Address);
        }

        /// <summary>The gateway is a guess, not an address of the phone: at home it is the router.</summary>
        [TestCase(LinkErrors.UnknownDevice, "The phone no longer knows this headset. Pair again.")]
        [TestCase(LinkErrors.BadProof, "Pair again.")]
        public void AnUnreachableGatewayDoesNotHideThePhonesRefusal(string code, string sentence)
        {
            phone.Refusing[Saved] = code;
            phone.Trouble[Gateway] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume);
            target.LastResort = () => Gateway;
            link.Start(target);
            Run(500);

            CollectionAssert.AreEqual(new[] { Saved, Gateway }, phone.Dialled);
            Assert.AreEqual(sentence, ends.Single().Message);
            Assert.AreEqual(ConnectorState.Waiting, link.State, "still unproven, so it keeps trying");
            Run(1000);
            Assert.AreEqual(4, phone.Dialled.Count);
        }

        /// <summary>The phone may be at the address that did not answer, and the refusal a stranger's.</summary>
        [Test]
        public void AnUnreachableSavedAddressStillOutweighsARefusal()
        {
            const string other = "192.168.1.31";
            phone.Refusing[Saved] = LinkErrors.UnknownDevice;
            phone.Trouble[other] = phone.Trouble[Gateway] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume);
            target.Addresses.Add(other);
            target.LastResort = () => Gateway;
            link.Start(target);
            Run(500);

            Assert.AreEqual(LinkEndKind.Unreachable, ends.Single().Kind);
            Assert.AreEqual(ConnectorState.Waiting, link.State);
        }

        [Test]
        public void APcsRefusalStillStops()
        {
            phone.Kind = PeerKind.Pc;
            phone.PcId = FakePc.Id;
            phone.Refusing[Saved] = LinkErrors.UnknownDevice;
            phone.Trouble[Gateway] = "SocketException ConnectionRefused";
            LinkTarget target = Target(LinkModes.Resume, PeerKind.Pc);
            target.Addresses.Add(Gateway);
            link.Start(target);
            Run(5000);

            Assert.AreEqual(ConnectorState.Stopped, link.State);
            Assert.AreEqual(LinkEndKind.Refused, ends.Single().Kind);
            CollectionAssert.AreEqual(new[] { Saved, Gateway }, phone.Dialled);
        }
    }
}
