using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class PairingPayloadTests
    {
        const string Rest = "&p=47800&i=pc_ffeeddccbbaa9988&s=AAECAwQFBgcICQoLDA0ODw";

        [Test]
        public void ReadsAQrCode()
        {
            PairingPayload payload;
            Assert.AreEqual(PairingParse.Ok,
                PairingPayload.TryParseUri("q3hud://pair?v=1&a=192.168.1.20&n=My%20PC" + Rest, out payload));
            CollectionAssert.AreEqual(new[] { "192.168.1.20" }, payload.Addresses);
            Assert.AreEqual("My PC", payload.PcName);
            Assert.AreEqual(16, payload.Secret.Length);
            Assert.AreEqual(LinkModes.PairQr, payload.Mode);
        }

        [TestCase("q3hud://other?v=1", PairingParse.NotPairing)]
        [TestCase(null, PairingParse.NotPairing)]
        [TestCase("q3hud://pair", PairingParse.Invalid)]
        [TestCase("q3hud://pair?v=9", PairingParse.VersionUnsupported)]
        [TestCase("q3hud://pair?v=1&a=10.0.0.1,10.0.0.2,10.0.0.3" + Rest, PairingParse.Invalid)]
        [TestCase("q3hud://pair?v=1&a=10.1" + Rest, PairingParse.Invalid)]
        [TestCase("q3hud://pair?v=1&a=010.0.0.1" + Rest, PairingParse.Invalid)]
        [TestCase("q3hud://pair?v=1&a=localhost" + Rest, PairingParse.Invalid)]
        public void RefusesOtherText(string text, PairingParse expected)
        {
            PairingPayload payload;
            Assert.AreEqual(expected, PairingPayload.TryParseUri(text, out payload));
            Assert.IsNull(payload);
        }

        [TestCase("192.168.1.20", 47800)]
        [TestCase(" 192.168.1.20:5000 ", 5000)]
        public void ReadsATypedAddress(string address, int port)
        {
            PairingPayload payload;
            Assert.AreEqual(PairingParse.Ok, PairingPayload.TryParseTyped(address, "7k3m-9qxt", out payload));
            Assert.AreEqual("192.168.1.20", payload.Addresses[0]);
            Assert.AreEqual(port, payload.Port);
            Assert.AreEqual("7K3M9QXT", payload.Code);
            Assert.AreEqual(LinkModes.PairCode, payload.Mode);
            Assert.IsEmpty(payload.PcId);
        }

        [TestCase("8.8.8.8", "7K3M9QXT", PairingParse.BadAddress)]
        [TestCase("mypc.local", "7K3M9QXT", PairingParse.BadAddress)]
        [TestCase("192.168.1.20:0", "7K3M9QXT", PairingParse.BadAddress)]
        [TestCase("192.168.1.20:", "7K3M9QXT", PairingParse.BadAddress)]
        [TestCase(null, "7K3M9QXT", PairingParse.BadAddress)]
        [TestCase("192.168.1.20", "7K3M", PairingParse.BadCode)]
        public void RefusesBadTyping(string address, string code, PairingParse expected)
        {
            PairingPayload payload;
            Assert.AreEqual(expected, PairingPayload.TryParseTyped(address, code, out payload));
            Assert.IsNull(payload);
        }

        [Test]
        public void APhonesCodeSaysSo()
        {
            const string Phone = "q3hud://pair?v=1&a=192.168.43.1&p=47800&s=AAECAwQFBgcICQoLDA0ODw";
            PairingPayload payload;
            Assert.AreEqual(PairingParse.Ok,
                PairingPayload.TryParseUri(Phone + "&i=ph_ffeeddccbbaa9988&k=phone", out payload));
            Assert.AreEqual(PeerKind.Phone, payload.Peer);
            Assert.AreEqual("ph_ffeeddccbbaa9988", payload.PcId);

            foreach (string bad in new[]
                {
                    "&i=ph_ffeeddccbbaa9988", "&i=pc_ffeeddccbbaa9988&k=phone", "&i=pc_ffeeddccbbaa9988&k=pc",
                    "&i=ph_ffeeddccbbaa9988&k=Phone", "&i=ph_ffeeddccbbaa9988&k="
                })
                Assert.AreEqual(PairingParse.Invalid, PairingPayload.TryParseUri(Phone + bad, out payload), bad);
        }

        [Test]
        public void ATypedCodeIsForThePageItWasTypedOn()
        {
            PairingPayload payload;
            PairingPayload.TryParseTyped("192.168.43.1", "7K3M9QXT", out payload);
            Assert.AreEqual(PeerKind.Pc, payload.Peer);
            PairingPayload.TryParseTyped("192.168.43.1", "7K3M9QXT", out payload, PeerKind.Phone);
            Assert.AreEqual(PeerKind.Phone, payload.Peer);
        }

        static PairingRecord Record(string pcId)
        {
            var record = new PairingRecord
            {
                PcId = pcId, DeviceId = "hs_0011223344556677", Secret = LinkProof.Base64Url(new byte[32])
            };
            record.Addresses.Add("192.168.43.1");
            return record;
        }

        [Test]
        public void ARecordIsForOneKind()
        {
            PairingRecord phone = Record("ph_ffeeddccbbaa9988"), pc = Record("pc_ffeeddccbbaa9988");
            Assert.IsTrue(phone.IsValid);
            Assert.IsTrue(phone.IsFor(PeerKind.Phone));
            Assert.IsFalse(phone.IsFor(PeerKind.Pc));
            Assert.IsTrue(pc.IsFor(PeerKind.Pc));
            Assert.IsFalse(pc.IsFor(PeerKind.Phone));
            Assert.IsFalse(Record("hs_0011223344556677").IsValid);
            phone.Secret = "short";
            Assert.IsFalse(phone.IsFor(PeerKind.Phone));
        }

        [Test]
        public void KnownAddressesFollowThePresentOnesUpToEight()
        {
            PairingRecord record = Record("ph_ffeeddccbbaa9988");
            record.Addresses.Add("10.0.0.1");
            var older = new List<string> { "10.0.0.1", "8.8.8.8" };
            for (int i = 2; i <= 9; i++) older.Add("10.0.0." + i);
            record.KeepKnown(older);
            CollectionAssert.AreEqual(new[]
            {
                "192.168.43.1", "10.0.0.1", "10.0.0.2", "10.0.0.3", "10.0.0.4", "10.0.0.5", "10.0.0.6", "10.0.0.7"
            }, record.Addresses);
            Assert.AreEqual(PairingRecord.MaxKnownAddresses, record.Addresses.Count);
            record.KeepKnown(null);
            Assert.AreEqual(8, record.Addresses.Count);
        }

        [Test]
        public void OnlyAsciiLettersAreUpperCased()
        {
            Assert.IsNull(PairingPayload.NormaliseCode("7K3M9QX\u017F"));    // long s upper-cases to S
            Assert.IsNull(PairingPayload.NormaliseCode("7K3M\t9QXT"));
        }

        [Test]
        public void ARecordIsValidOnlyWhenItCanReconnect()
        {
            var record = new PairingRecord
            {
                PcId = "pc_ffeeddccbbaa9988", DeviceId = "hs_0011223344556677",
                Secret = LinkProof.Base64Url(new byte[32])
            };
            record.Addresses.AddRange(new[] { "10.0.0.5", "192.168.1.20", "10.0.0.5", "8.8.8.8" });
            record.Normalise();
            record.Prefer("192.168.1.20");

            PairingRecord read;
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(record), out read));
            Assert.IsTrue(read.IsValid);
            CollectionAssert.AreEqual(new[] { "192.168.1.20", "10.0.0.5" }, read.Addresses);
            read.Secret = "short";
            Assert.IsFalse(read.IsValid);
            Assert.IsFalse(new PairingRecord().IsValid);
        }
    }
}
