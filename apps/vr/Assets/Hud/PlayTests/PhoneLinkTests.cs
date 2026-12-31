using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The link service with a PC and a phone, both played by the test. Its files are in memory and
    /// nothing connects. Content is the developer's own, so each test takes back what it adds.
    /// </summary>
    public sealed class PhoneLinkTests
    {
        const string TestId = "link-test";
        const string Data = "{\"type\":\"sensors.data\",\"v\":1,\"atMs\":5,\"battery\":{\"percent\":80},\"later\":1}";
        const string Align = "{\"type\":\"sensors.align\",\"atMs\":6}";

        HudApp app;
        LinkService link;
        MemoryLinkFiles files;
        FakeServer pc, phone;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return LinkTestRun.LoadScene();
            app = HudApp.Instance;
            pc = FakeServer.Pc();
            phone = FakeServer.Phone();
            files = new MemoryLinkFiles();
        }

        [TearDown]
        public void TearDown()
        {
            if (link != null) link.Dispose();
            link = null;
        }

        void Open(bool pcPaired = true, bool phonePaired = true)
        {
            if (pcPaired) files.Pairing = pc.Record();
            if (phonePaired) files.PhonePairing = phone.Record();
            link = new LinkService(app, app.Services,
                new LinkParts { Files = files, CreateTransport = _ => new Switchboard(pc, phone) });
        }

        IEnumerator Until(System.Func<bool> done, string what) { return LinkTestRun.Until(link, done, what); }

        IEnumerator BothSynced()
        {
            return Until(() => link.Pc.LastSyncUtcMs > 0 && link.Phone.LastSyncUtcMs > 0, "both first syncs");
        }

        static string Qr(FakeServer server)
        {
            return "q3hud://pair?v=1&a=127.0.0.1&p=" + server.Port + "&i=" + server.Id
                + (server.Kind == PeerKind.Phone ? "&k=phone" : "") + "&n=Test&s=" + LinkProof.Base64Url(server.Secret);
        }

        [UnityTest]
        public IEnumerator BothPeersConnectUnderTheirOwnNames()
        {
            Open();
            yield return BothSynced();
            Assert.AreEqual(LinkStatus.Connected, link.Pc.State);
            Assert.AreEqual(LinkStatus.Connected, link.Phone.State);
            Assert.AreEqual(pc.Name, link.Pc.Name);
            Assert.AreEqual(phone.Name, link.Phone.Name);
        }

        [UnityTest]
        public IEnumerator ANoteListFromThePhoneReachesThePcUnchanged()
        {
            Open();
            yield return BothSynced();
            string id = DocumentIds.Notes(TestId);
            try
            {
                var list = new NoteList { Id = TestId, Name = "Link test" };
                list.Lines.Add(new NoteLine { Text = "from the phone" });
                var rev = new Revision(HudTime.Now.UtcMs + 1000, phone.Id);
                phone.SayDocs(new LinkDocument { Id = id, Rev = rev, Body = HudDocuments.Write(list) });
                yield return Until(() => pc.SentDocs.Any(doc => doc.Id == id), "the list at the PC");
                Assert.AreEqual(rev, pc.SentDocs.First(doc => doc.Id == id).Rev);
                Assert.IsFalse(phone.SentDocs.Any(doc => doc.Id == id), "never back to the sender");
            }
            finally
            {
                app.State.Notes.RemoveById(TestId);
                app.MarkStateDirty();
            }
        }

        [UnityTest]
        public IEnumerator PairingAPhoneLeavesThePcAndTheScanServerAlone()
        {
            Open(phonePaired: false);
            yield return Until(() => link.Pc.LastSyncUtcMs > 0, "the first sync");
            PairingRecord record = files.Pairing;
            string url = app.State.Scan.ServerUrl, model = app.State.Scan.Model;
            bool enabled = app.State.Scan.ServerEnabled;

            phone.Secret = LinkProof.RandomBytes(LinkProtocol.PairingSecretBytes);
            link.Phone.Pair(Qr(phone));
            yield return Until(() => link.Phone.Status().Stage == PairStage.Paired, "the pairing");

            Assert.AreSame(record, files.Pairing);
            Assert.AreEqual(LinkStatus.Connected, link.Pc.State);
            Assert.IsTrue(files.PhonePairing.IsFor(PeerKind.Phone));
            Assert.AreEqual(url, app.State.Scan.ServerUrl);
            Assert.AreEqual(model, app.State.Scan.Model);
            Assert.AreEqual(enabled, app.State.Scan.ServerEnabled);
        }

        [UnityTest]
        public IEnumerator ACodeOfTheOtherKindIsRefused()
        {
            Open(pcPaired: false, phonePaired: false);
            pc.Secret = LinkProof.RandomBytes(LinkProtocol.PairingSecretBytes);
            phone.Secret = LinkProof.RandomBytes(LinkProtocol.PairingSecretBytes);
            link.Pc.Pair(Qr(phone));
            link.Phone.Pair(Qr(pc));
            link.Tick(HudTime.Now);
            yield return null;
            Assert.AreEqual(PeerKinds.WrongKind(PeerKind.Pc), link.Pc.Status().Message);
            Assert.AreEqual(PeerKinds.WrongKind(PeerKind.Phone), link.Phone.Status().Message);
            Assert.AreEqual(LinkStatus.Unpaired, link.Pc.State);
            Assert.AreEqual(LinkStatus.Unpaired, link.Phone.State);
            Assert.IsEmpty(pc.Got);
            Assert.IsEmpty(phone.Got);
        }

        [UnityTest]
        public IEnumerator SensorsFlowOnlyWhileSubscribedOnThisLink()
        {
            Open(pcPaired: false);
            var data = new List<JObject>();
            var aligns = new List<JObject>();
            int connected = 0, disconnected = 0;
            link.Phone.SensorData += data.Add;
            link.Phone.AlignRequested += aligns.Add;
            link.Phone.Connected += () => connected++;
            link.Phone.Disconnected += () => disconnected++;
            var wanted = new[] { "location", "heading" };

            Assert.IsFalse(link.Phone.SendSensorSub(wanted), "no link yet");
            yield return Until(() => connected == 1, "the link");

            // The align that follows shows that the data before it has been read.
            yield return Feed(aligns);
            Assert.IsEmpty(data, "nothing is subscribed");

            Assert.IsTrue(link.Phone.SendSensorSub(wanted, "slow"));
            SensorsSubMessage sub = phone.Got.OfType<SensorsSubMessage>().Last();
            CollectionAssert.AreEqual(wanted, sub.Groups);
            Assert.AreEqual("slow", sub.LocationRate);
            yield return Feed(aligns);
            Assert.AreEqual(1, data.Count);
            Assert.IsTrue(JToken.DeepEquals(JObject.Parse(Data), data[0]));
            Assert.IsTrue(JToken.DeepEquals(JObject.Parse(Align), aligns.Last()));

            Assert.IsTrue(link.Phone.SendSensorSub(new string[0]));
            yield return Feed(aligns);
            Assert.AreEqual(1, data.Count, "the feed was stopped");

            Assert.IsTrue(link.Phone.SendSensorSub(wanted));
            phone.Break();
            yield return Until(() => disconnected == 1, "the loss of the link");
            Assert.IsFalse(link.Phone.SendSensorSub(wanted));
            yield return Until(() => connected == 2, "the next link");
            yield return Feed(aligns);
            Assert.AreEqual(1, data.Count, "a new link starts unsubscribed");
        }

        IEnumerator Feed(List<JObject> aligns)
        {
            int before = aligns.Count;
            phone.Say(Data);
            phone.Say(Align);
            return Until(() => aligns.Count > before, "an align");
        }

        [UnityTest]
        public IEnumerator APhoneIsToldLinkTimeWhileAPcSetsIt()
        {
            Open();
            yield return BothSynced();
            // The first pings may go out before the PC is measured; one soon carries the link time.
            yield return Until(() => phone.Got.OfType<PingMessage>().Any(ping => ping.LinkMs != null), "the link time");
            Assert.IsTrue(pc.Got.OfType<PingMessage>().All(ping => ping.LinkMs == null));
        }

        [UnityTest]
        public IEnumerator APhoneAloneIsNotToldLinkTime()
        {
            Open(pcPaired: false);
            yield return Until(() => link.Phone.LastSyncUtcMs > 0, "the first sync");
            Assert.IsTrue(phone.Got.OfType<PingMessage>().All(ping => ping.LinkMs == null));
        }

        /// <summary>0, and what an earlier run measured on the phone alone.</summary>
        static readonly long[] StoredOffsets = { 0, 7000 };

        /// <summary>Protocol 12.3: linkMs only once the offset has been measured on the PC's link.</summary>
        [UnityTest]
        public IEnumerator APhoneIsNotToldLinkTimeBeforeThePcIsMeasured([ValueSource(nameof(StoredOffsets))] long offsetMs)
        {
            if (offsetMs != 0) files.Stored = Index(offsetMs, false);
            pc.Off = true;
            Open();
            yield return Until(() => link.Phone.LastSyncUtcMs > 0, "the phone's first sync");
            Assert.IsNotEmpty(phone.Got.OfType<PingMessage>());
            Assert.IsTrue(phone.Got.OfType<PingMessage>().All(ping => ping.LinkMs == null));
        }

        static SyncIndex Index(long offsetMs, bool? pcMeasured)
        {
            var index = new SyncIndex
                { DeviceId = FakeServer.Headset, ClockOffsetMs = offsetMs, PcMeasured = pcMeasured };
            index.Normalise();
            return index;
        }

        [UnityTest]
        public IEnumerator AnOlderFileWithAPairedPcCountsAsMeasured()
        {
            files.Stored = Index(7000, null);
            pc.Off = true;
            Open();
            yield return Until(() => link.Phone.LastSyncUtcMs > 0, "the phone's first sync");
            Assert.IsTrue(phone.Got.OfType<PingMessage>().All(ping => ping.LinkMs != null));
        }

        [UnityTest]
        public IEnumerator AForgottenPhoneLeavesNoLastSync()
        {
            Open();
            yield return BothSynced();
            link.Phone.Forget();
            Assert.AreEqual(0, link.Phone.LastSyncUtcMs);
            Assert.Greater(link.Pc.LastSyncUtcMs, 0, "the PC's stays");
        }

        [UnityTest]
        public IEnumerator ADifferentPhoneDoesNotInheritTheLastSync()
        {
            FakeServer other = FakeServer.OtherPhone();
            other.Mute = true;
            other.Secret = LinkProof.RandomBytes(LinkProtocol.PairingSecretBytes);
            files.Pairing = pc.Record();
            files.PhonePairing = phone.Record();
            link = new LinkService(app, app.Services,
                new LinkParts { Files = files, CreateTransport = _ => new Switchboard(pc, phone, other) });
            yield return BothSynced();

            link.Phone.Pair(Qr(other));
            yield return Until(() => other.Got.OfType<ManifestMessage>().Any(), "the new phone's link");
            Assert.AreEqual(PairStage.Paired, link.Phone.Status().Stage);
            Assert.AreEqual(0, link.Phone.LastSyncUtcMs);
        }

        [UnityTest]
        public IEnumerator ALostLinkKeepsTheLastSync()
        {
            Open();
            yield return BothSynced();
            int disconnected = 0;
            link.Phone.Disconnected += () => disconnected++;
            phone.Break();
            yield return Until(() => disconnected == 1, "the loss of the link");
            Assert.Greater(link.Phone.LastSyncUtcMs, 0);
        }

        [UnityTest]
        public IEnumerator ForgettingThePhoneLeavesThePcLinked()
        {
            Open();
            yield return BothSynced();
            link.Phone.Forget();
            Assert.AreEqual(LinkStatus.Unpaired, link.Phone.State);
            Assert.IsNull(files.PhonePairing);
            Assert.IsNotNull(files.Pairing);
            Assert.AreEqual(LinkStatus.Connected, link.Pc.State);
        }

        [UnityTest]
        public IEnumerator ForgettingThePcLeavesThePhoneLinked()
        {
            Open();
            yield return BothSynced();
            link.Pc.Forget();
            Assert.AreEqual(LinkStatus.Unpaired, link.Pc.State);
            Assert.IsNull(files.Pairing);
            Assert.IsNotNull(files.PhonePairing);
            Assert.AreEqual(LinkStatus.Connected, link.Phone.State);
        }
    }
}
