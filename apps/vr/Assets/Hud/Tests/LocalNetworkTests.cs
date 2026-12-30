using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class LocalNetworkTests
    {
        [TestCase("127.0.0.1")]
        [TestCase("localhost")]
        [TestCase("10.0.0.5")]
        [TestCase("172.16.4.1")]
        [TestCase("172.31.255.255")]
        [TestCase("192.168.1.20")]
        [TestCase("169.254.3.4")]
        [TestCase("100.101.102.103")]
        [TestCase("[::1]")]
        [TestCase("fe80::1")]
        [TestCase("fd12:3456::1")]
        public void LocalHostsAreLocal(string host) { Assert.IsTrue(LocalNetwork.IsLocalHost(host)); }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("8.8.8.8")]
        [TestCase("172.32.0.1")]
        [TestCase("192.169.1.1")]
        [TestCase("example.com")]
        [TestCase("homelab")]
        [TestCase("server.local")]
        [TestCase("134744072")]      // 8.8.8.8 written as one number
        [TestCase("0x8.8.8.8")]
        [TestCase("local.example.com")]
        [TestCase("2001:4860:4860::8888")]
        public void OtherHostsAreNot(string host) { Assert.IsFalse(LocalNetwork.IsLocalHost(host)); }

        [Test]
        public void PlainHttpIsRefusedOutsideTheLocalNetwork()
        {
            Assert.IsNull(DescriberApi.Endpoint("http://example.com:8888"));
            Assert.IsNull(DescriberApi.Endpoint("example.com"));
            Assert.IsNull(DescriberApi.ModelsUrl("http://8.8.8.8"));
            Assert.AreEqual(LocalNetwork.NeedsHttps, DescriberApi.AddressProblem("example.com"));
        }

        [Test]
        public void OriginIsSchemeHostAndPort()
        {
            Assert.AreEqual("http://192.168.1.20:8888", DescriberApi.Origin("192.168.1.20:8888/v1"));
            Assert.AreEqual("https://example.com:443", DescriberApi.Origin("https://Example.com/proxy"));
            Assert.AreEqual(DescriberApi.Origin("192.168.1.20:8888"), DescriberApi.Origin(DescriberApi.ModelsUrl("192.168.1.20:8888")));
            Assert.AreNotEqual(DescriberApi.Origin("192.168.1.20:8888"), DescriberApi.Origin("192.168.1.21:8888"));
            Assert.IsNull(DescriberApi.Origin("http://example.com"));
        }

        [Test]
        public void PlainHttpIsAllowedAtHomeAndHttpsAnywhere()
        {
            Assert.AreEqual("http://192.168.1.20:8888/v1/chat/completions", DescriberApi.Endpoint("192.168.1.20:8888"));
            Assert.AreEqual("https://example.com/v1/chat/completions", DescriberApi.Endpoint("https://example.com"));
            Assert.IsNull(DescriberApi.AddressProblem("192.168.1.20:8888"));
            Assert.IsNull(DescriberApi.AddressProblem("https://example.com"));
            Assert.AreEqual(DescriberApi.BadAddress, DescriberApi.AddressProblem("not a url"));
            Assert.IsTrue(DescriberApi.IsEncrypted("https://example.com"));
            Assert.IsFalse(DescriberApi.IsEncrypted("192.168.1.20:8888"));
        }
    }
}
