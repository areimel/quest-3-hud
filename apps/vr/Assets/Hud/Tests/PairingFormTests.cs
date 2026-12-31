using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class PairingFormTests
    {
        [Test]
        public void AnAddressMustBeLocalAndMayCarryAPort()
        {
            var form = new PairingForm();
            Assert.IsNull(form.SetAddress(" 192.168.1.20 "));
            Assert.AreEqual("192.168.1.20", form.Address);
            Assert.AreEqual(0, form.Port);

            Assert.IsNull(form.SetAddress("10.0.0.5:5000"));
            Assert.AreEqual("10.0.0.5", form.Address);
            Assert.AreEqual(5000, form.Port);

            Assert.AreEqual(PairingForm.NeedAddress, form.SetAddress("example.com"));
            Assert.AreEqual("", form.Address);
            Assert.IsNull(form.SetAddress(""));
        }

        [Test]
        public void APortIsOptional()
        {
            var form = new PairingForm();
            Assert.IsNull(form.SetPort("8000"));
            Assert.AreEqual(8000, form.Port);
            Assert.IsNull(form.SetPort(""));
            Assert.AreEqual(0, form.Port);
            foreach (string bad in new[] { "0", "70000", "-1", "port" })
            {
                Assert.AreEqual(PairingForm.BadPort, form.SetPort(bad), bad);
                Assert.AreEqual(0, form.Port, bad);
            }
        }

        [Test]
        public void ACodeIsNormalisedAndCheckedBeforeConnecting()
        {
            var form = new PairingForm();
            Assert.AreEqual(PairingForm.NeedAddress, form.Missing);
            form.SetAddress("192.168.1.20");
            Assert.AreEqual(PairingForm.NeedCode, form.Missing);

            Assert.AreEqual(PairingForm.BadCode, form.SetCode("123"));
            Assert.AreEqual("", form.Code);
            Assert.IsNull(form.SetCode("7k3m-9qxt"));
            Assert.AreEqual("7K3M9QXT", form.Code);
            Assert.IsNull(form.Missing);

            form.Clear();
            Assert.AreEqual("", form.Address + form.Code);
            Assert.AreEqual(0, form.Port);
        }

        [Test]
        public void TheWordsFollowTheKind()
        {
            var form = new PairingForm(PeerKind.Phone);
            Assert.AreEqual("Enter the phone's local IP address.", form.Missing);
            Assert.AreEqual("Enter the phone's local IP address.", form.SetAddress("example.com"));
            form.SetAddress("192.168.43.1");
            Assert.AreEqual("Enter the code shown on the phone.", form.Missing);
            Assert.AreEqual(PairingForm.NeedAddress, PairingForm.NeedAddressFor(PeerKind.Pc));
            Assert.AreEqual(PairingForm.NeedCode, PairingForm.NeedCodeFor(PeerKind.Pc));
        }

        [Test]
        public void TheLastSyncIsWordedByItsAge()
        {
            const long Now = 1000000000000, Minute = 60000;
            Assert.AreEqual("Not synced yet", PairingForm.LastSync(0, Now));
            Assert.AreEqual("Last sync just now", PairingForm.LastSync(Now - 59000, Now));
            Assert.AreEqual("Last sync just now", PairingForm.LastSync(Now + Minute, Now));
            Assert.AreEqual("Last sync 5 min ago", PairingForm.LastSync(Now - 5 * Minute, Now));
            Assert.AreEqual("Last sync 2 h ago", PairingForm.LastSync(Now - 150 * Minute, Now));
            Assert.AreEqual("Last sync 3 d ago", PairingForm.LastSync(Now - 3 * 24 * 60 * Minute, Now));
        }
    }
}
