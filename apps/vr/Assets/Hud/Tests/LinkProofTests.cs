using System.Linq;
using System.Text;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class LinkProofTests
    {
        static byte[] Repeat(byte value, int count) { return Enumerable.Repeat(value, count).ToArray(); }

        static byte[] Range(int first, int count) { return Enumerable.Range(first, count).Select(i => (byte)i).ToArray(); }

        static byte[] Ascii(string text) { return Encoding.ASCII.GetBytes(text); }

        [Test]
        public void HmacMatchesRfc4231()
        {
            Assert.AreEqual("b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7",
                LinkProof.Hex(LinkProof.Hmac(Repeat(0x0b, 20), Ascii("Hi There"))));
            Assert.AreEqual("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843",
                LinkProof.Hex(LinkProof.Hmac(Ascii("Jefe"), Ascii("what do ya want for nothing?"))));
            Assert.AreEqual("60e431591ee0b67f0d8a26aacbf5b77f8e0bc6213728c5140546040f0ee37f54",
                LinkProof.Hex(LinkProof.Hmac(Repeat(0xaa, 131), Ascii("Test Using Larger Than Block-Size Key - Hash Key First"))));
        }

        [Test]
        public void DeriveMatchesRfc5869()
        {
            Assert.AreEqual("3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf",
                LinkProof.Hex(LinkProof.Derive(Repeat(0x0b, 22), Range(0, 13), Range(0xf0, 10))));
            Assert.AreEqual("8da4e775a563c18f715f802a063c5a31b8a11f5c5ee1879ec3454e5f3c738d2d",
                LinkProof.Hex(LinkProof.Derive(Repeat(0x0b, 22), new byte[0], new byte[0])));
        }

        [Test]
        public void PrefixedWritesBigEndianLengths()
        {
            Assert.AreEqual("0001610000", LinkProof.Hex(LinkProof.Prefixed(Ascii("a"), new byte[0])));
            Assert.AreEqual("0100", LinkProof.Hex(LinkProof.Prefixed(new byte[256])).Substring(0, 4));
        }

        [Test]
        public void Base64UrlNeedsTheStatedLengthAndNoPadding()
        {
            byte[] bytes;
            Assert.AreEqual("_-8", LinkProof.Base64Url(new byte[] { 0xff, 0xef }));
            Assert.IsTrue(LinkProof.TryBase64Url("_-8", 2, out bytes));
            CollectionAssert.AreEqual(new byte[] { 0xff, 0xef }, bytes);
            Assert.IsFalse(LinkProof.TryBase64Url("_-8=", 2, out bytes));
            Assert.IsFalse(LinkProof.TryBase64Url("/+8", 2, out bytes));
            Assert.IsFalse(LinkProof.TryBase64Url("_-8", 3, out bytes));
            Assert.IsFalse(LinkProof.TryBase64Url(null, 2, out bytes));
        }

        [Test]
        public void TheCodeSaltIsSignedOnlyWithATypedCode()
        {
            var transcript = new LinkTranscript
            {
                Mode = LinkModes.Resume, DeviceId = "hs_0011223344556677", PcId = "pc_ffeeddccbbaa9988",
                HeadsetNonce = new byte[32], PcNonce = new byte[32]
            };
            byte[] without = transcript.ToBytes();
            transcript.CodeSalt = Range(0, 16);
            CollectionAssert.AreEqual(without, transcript.ToBytes());
            transcript.Mode = LinkModes.PairCode;
            StringAssert.EndsWith("0010" + LinkProof.Hex(Range(0, 16)), LinkProof.Hex(transcript.ToBytes()));
        }

        [Test]
        public void TheDescriberKeyIsAPlainApiKeyAndNotTheSecret()
        {
            byte[] secret = Range(1, 32);
            string key = LinkProof.DescriberKey(secret);
            Assert.AreEqual(47, key.Length);
            StringAssert.StartsWith(LinkProof.DescriberKeyPrefix, key);
            Assert.AreEqual(key, ApiKeyText.Clean(key));
            StringAssert.DoesNotContain(LinkProof.Base64Url(secret), key);
            CollectionAssert.AreNotEqual(secret, LinkProof.HttpKey(secret));
        }

        [Test]
        public void RandomValuesAreFresh()
        {
            Assert.AreEqual(32, LinkProof.NewNonce().Length);
            CollectionAssert.AreNotEqual(LinkProof.NewNonce(), LinkProof.NewNonce());
            Assert.IsTrue(LinkProof.IsDeviceId(LinkProof.NewDeviceId("hs_"), "hs_"));
            Assert.IsFalse(LinkProof.IsDeviceId("hs_0011223344556677", "pc_"));
            Assert.IsFalse(LinkProof.IsDeviceId("hs_00112233445566AA", "hs_"));
        }

        [Test]
        public void SignedRequestsCarryTheirOwnNonce()
        {
            byte[] key = Range(0, 32);
            SignedRequest request = LinkProof.SignRequest(key, "GET", "/v1/scans/a/picture", "hs_0011223344556677", 1000, null);
            byte[] nonce;
            Assert.IsTrue(LinkProof.TryBase64Url(request.Nonce, 16, out nonce));
            Assert.AreEqual("1000", request.Time);
            byte[] message = LinkProof.HttpMessage("GET", "/v1/scans/a/picture", request.Device, 1000, nonce, new byte[0]);
            Assert.AreEqual(LinkProof.Base64Url(LinkProof.Hmac(key, message)), request.Signature);
        }

        [Test]
        public void FixedTimeEqualsRefusesOtherLengthsAndNull()
        {
            Assert.IsTrue(LinkProof.FixedTimeEquals(Range(0, 4), Range(0, 4)));
            Assert.IsFalse(LinkProof.FixedTimeEquals(Range(0, 4), Range(0, 3)));
            Assert.IsFalse(LinkProof.FixedTimeEquals(null, null));
        }
    }
}
