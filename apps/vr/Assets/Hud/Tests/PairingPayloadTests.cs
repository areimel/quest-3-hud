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
