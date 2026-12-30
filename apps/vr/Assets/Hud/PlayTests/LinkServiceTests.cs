using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The link service in the real scene, already paired with a PC played by the test. Its files are in
    /// memory and nothing connects. Content is the developer's own, so each test takes back what it adds.
    /// </summary>
    public sealed class LinkServiceTests
    {
        const string PcId = "pc_ffeeddccbbaa9988", DeviceId = "hs_0011223344556677";
        const string TestId = "link-test";
        const float TimeoutSeconds = 5f;
        /// <summary>Longer than the service gathers local edits.</summary>
        const float QuietSeconds = 1f;

        /// <summary>A paired headset that has never synced.</summary>
        sealed class MemoryFiles : ILinkFiles
        {
            public PairingRecord Pairing;
            public SyncIndex Index;

            public bool StateWasLost { get { return false; } }
            public PairingRecord LoadPairing() { return Pairing; }
            public bool SavePairing(PairingRecord record) { Pairing = record; return true; }
            public bool DeletePairing() { Pairing = null; return true; }

            public StoredIndex LoadIndex(out SyncIndex index)
            {
                index = new SyncIndex();
                index.Normalise();
                return StoredIndex.Missing;
            }

            public bool SaveIndex(SyncIndex index) { Index = index; return true; }
            public Dictionary<string, ScanPictureInfo> LoadLacking() { return null; }
            public bool SaveLacking(Dictionary<string, ScanPictureInfo> lacking) { return true; }
        }

        /// <summary>The PC and the connection to it in one.</summary>
        sealed class PcTransport : ILinkTransport
        {
            public readonly byte[] Secret = LinkProof.RandomBytes(LinkProtocol.DeviceSecretBytes);
            public readonly List<LinkMessage> Got = new List<LinkMessage>();
            readonly byte[] nonce = LinkProof.NewNonce();
            readonly Queue<TransportEvent> inbox = new Queue<TransportEvent>();
            HelloMessage hello;
            int seq;

            public TransportState State { get; private set; }

            public void Connect(Uri uri)
            {
                State = TransportState.Open;
                inbox.Enqueue(TransportEvent.Opened());
            }

            public void Close(int closeCode) { State = TransportState.Closed; }
            public void Dispose() { State = TransportState.Closed; }

            public bool TryReceive(out TransportEvent next)
            {
                next = inbox.Count > 0 ? inbox.Dequeue() : null;
                return next != null;
            }

            void Say(LinkMessage message) { inbox.Enqueue(TransportEvent.Message(LinkMessages.Write(message))); }

            public bool Send(string text)
            {
                if (State != TransportState.Open) return false;
                LinkMessage message;
                if (LinkMessages.Read(text, out message) != LinkRead.Ok) throw new InvalidOperationException("unreadable");
                Got.Add(message);
                switch (message)
                {
                    case HelloMessage said:
                        hello = said;
                        Say(new ChallengeMessage
                            { Protocol = 1, PcId = PcId, PcName = "Workshop PC", Nonce = LinkProof.Base64Url(nonce) });
                        break;
                    case AuthMessage _:
                        byte[] theirs;
                        LinkProof.TryBase64Url(hello.Nonce, LinkProtocol.NonceBytes, out theirs);
                        byte[] transcript = new LinkTranscript
                        {
                            Mode = hello.Mode, DeviceId = hello.DeviceId, PcId = PcId, HeadsetNonce = theirs, PcNonce = nonce
                        }.ToBytes();
                        byte[] key = LinkProof.ProofKey(Secret, theirs, nonce);
                        Say(new WelcomeMessage
                        {
                            Proof = LinkProof.Base64Url(LinkProof.PcProof(key, transcript)),
                            Addresses = new List<string> { "127.0.0.1" }, Port = 1, AppVersion = "0"
                        });
                        break;
                    case PingMessage ping:
                        Say(new PongMessage { SentMs = ping.SentMs, PcMs = ping.SentMs });
                        break;
                    case ManifestMessage manifest:
                        // This PC holds exactly what the headset does.
                        Say(new ManifestMessage { Docs = manifest.Docs });
                        Say(new DoneMessage());
                        break;
                    case DocsMessage docs:
                        Say(new AckMessage { Seq = docs.Seq });
                        break;
                }
                return true;
            }

            public void SayDocs(params LinkDocument[] docs)
            {
                Say(new DocsMessage { Seq = ++seq, Docs = docs.ToList() });
            }

            public bool Acknowledged { get { return Got.OfType<AckMessage>().Any(ack => ack.Seq == seq); } }
        }

        HudApp app;
        LinkService link;
        PcTransport pc;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;

            app = HudApp.Instance;
            Assert.IsNotNull(app);
            Assume.That(app.Link.State, Is.EqualTo(LinkStatus.Unpaired), "the developer's own data is paired");
            pc = new PcTransport();
            var files = new MemoryFiles
            {
                Pairing = new PairingRecord
                {
                    PcId = PcId, PcName = "Workshop PC", Addresses = new List<string> { "127.0.0.1" }, Port = 1,
                    Secret = LinkProof.Base64Url(pc.Secret), DeviceId = DeviceId
                }
            };
            link = new LinkService(app, app.Services, new LinkParts { Files = files, CreateTransport = _ => pc });
        }

        [TearDown]
        public void TearDown()
        {
            if (link != null) link.Dispose();
            link = null;
        }

        IEnumerator Until(Func<bool> done, string what)
        {
            float end = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, end, "Waiting for " + what);
                link.Tick(HudTime.Now);
                yield return null;
            }
        }

        IEnumerator Quiet()
        {
            for (float end = Time.realtimeSinceStartup + QuietSeconds; Time.realtimeSinceStartup < end;)
            {
                link.Tick(HudTime.Now);
                yield return null;
            }
        }

        IEnumerator Receive(params LinkDocument[] docs)
        {
            pc.SayDocs(docs);
            return Until(() => pc.Acknowledged, "an acknowledgement");
        }

        static Revision Rev(long later) { return new Revision(HudTime.Now.UtcMs + later, PcId); }

        static LinkDocument Doc(string id, long later, JObject body)
        {
            return new LinkDocument { Id = id, Rev = Rev(later), Body = body };
        }

        List<string> SentIds() { return pc.Got.OfType<DocsMessage>().SelectMany(m => m.Docs).Select(d => d.Id).ToList(); }

        [UnityTest]
        public IEnumerator ANoteListArrivesOnceAndGoes()
        {
            yield return Until(() => link.State == LinkStatus.Connected && link.LastSyncUtcMs > 0, "the first sync");
            Assert.AreEqual("Workshop PC", link.PcName);
            Assert.IsNull(link.Reason);
            string id = DocumentIds.Notes(TestId);
            try
            {
                var list = new NoteList { Id = TestId, Name = "Link test" };
                list.Lines.Add(new NoteLine { Text = "from the PC" });
                yield return Receive(Doc(id, 1000, HudDocuments.Write(list)));
                Assert.AreEqual("from the PC", app.State.Notes.Resolve(TestId).Lines[0].Text);
                yield return Quiet();
                CollectionAssert.DoesNotContain(SentIds(), id, "it must not come back");

                app.State.Notes.Resolve(TestId).Lines[0].Done = false;
                app.State.Notes.Resolve(TestId).Lines[0].Text = "changed here";
                app.MarkStateDirty();
                yield return Until(() => SentIds().Contains(id), "the wearer's edit");

                yield return Receive(new LinkDocument { Id = id, Rev = Rev(5000), Deleted = true });
                Assert.IsNull(app.State.Notes.Resolve(TestId));
            }
            finally
            {
                app.State.Notes.RemoveById(TestId);
                app.MarkStateDirty();
            }
        }

        [UnityTest]
        public IEnumerator TheActiveProfileIsReplacedWithOneRebuildAMessage()
        {
            yield return Until(() => link.LastSyncUtcMs > 0, "the first sync");
            string original = app.Active.Id;
            string id = DocumentIds.Profile(TestId);
            int rebuilds = 0;
            Action count = () => rebuilds++;
            app.Rebuilt += count;
            try
            {
                Profile profile = app.Active.CopyForTrial();
                profile.Id = TestId;
                profile.Name = "Link test";
                JObject prefs = HudDocuments.WritePrefs(app.State);
                prefs["activeProfileId"] = TestId;
                yield return Receive(Doc(id, 1000, HudDocuments.Write(profile)), Doc(DocumentIds.Prefs, 1000, prefs));
                Assert.AreEqual(TestId, app.Active.Id);
                Assert.AreEqual(1, rebuilds);

                profile.Name = "Renamed";
                yield return Receive(Doc(id, 2000, HudDocuments.Write(profile)));
                Assert.AreEqual("Renamed", app.Active.Name);
                Assert.AreSame(app.Profiles.Get(TestId), app.Active);
                Assert.AreEqual(2, rebuilds);

                yield return Receive(new LinkDocument { Id = id, Rev = Rev(3000), Deleted = true });
                Assert.AreNotEqual(TestId, app.Active.Id);
                CollectionAssert.DoesNotContain(app.Profiles.Ids, TestId);
                Assert.AreEqual(3, rebuilds);
                yield return Quiet();
                CollectionAssert.DoesNotContain(SentIds(), id, "nothing about the profile comes back");
            }
            finally
            {
                app.Rebuilt -= count;
                app.Profiles.Delete(TestId);
                app.SwitchProfile(original);
            }
        }

        [UnityTest]
        public IEnumerator ForgettingTellsThePcAndUnpairs()
        {
            yield return Until(() => link.State == LinkStatus.Connected, "the link");
            link.Forget();
            Assert.AreEqual(LinkStatus.Unpaired, link.State);
            Assert.IsInstanceOf<UnpairMessage>(pc.Got.Last());
            Assert.AreEqual(TransportState.Closed, pc.State);
        }

        [Test]
        public void ACodeThatCannotBeRightFailsAtOnce()
        {
            link.Pair("https://example.com/");
            Assert.AreEqual(PairStage.Failed, link.Status().Stage);
            Assert.IsNotNull(link.Status().Message);
            link.PairWithCode("example.com", 0, "7K3M-9QXT");
            Assert.AreEqual("Enter the PC's local IP address.", link.Status().Message);
            link.PairWithCode("192.168.1.20", 0, "123");
            Assert.AreEqual("The code has 8 letters and digits.", link.Status().Message);
        }
    }
}
