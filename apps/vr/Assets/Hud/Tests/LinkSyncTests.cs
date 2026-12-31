using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>
    /// What is sent and given a revision, with the PC played by the test. Arriving documents are in
    /// LinkSyncIncomingTests.cs.
    /// </summary>
    public sealed partial class LinkSyncTests
    {
        const string Pc = "pc_ffeeddccbbaa9988";
        const long Utc = 1798675200000, Offset = 5000;

        FakeContent content;
        LinkEdits edits;
        LinkHub hub;
        LinkSync sync;
        List<LinkMessage> sent;
        long now;

        long LinkNow { get { return Utc + now + Offset; } }

        static Profile MakeProfile(string id)
        {
            var profile = new Profile { Id = id, Name = id, ThemeId = "phosphor" };
            profile.Groups.Add(new WidgetGroup
                { Id = "g", Section = "Right", Widgets = new List<WidgetPlacement> { new WidgetPlacement { Widget = "notes" } } });
            profile.Normalise();
            return profile;
        }

        static string[] Shipped() { return new[] { HudJson.Write(MakeProfile("desk")) }; }

        [SetUp]
        public void SetUp()
        {
            now = 0;
            content = new FakeContent(Shipped());
            Create(null, StoredIndex.Missing);
        }

        void Create(SyncIndex index, StoredIndex stored, bool stateLost = false)
        {
            if (index == null) index = new SyncIndex();
            index.Normalise();
            var shipped = new ShippedProfiles(Shipped());
            edits = new LinkEdits(index, stored, stateLost, shipped, () => content.Content);
            hub = new LinkHub(edits, content, shipped, _ => { });
            sync = hub.Pc;
            sent = new List<LinkMessage>();
        }

        bool Send(LinkMessage message)
        {
            // As on the wire, so that nothing the headset changes later shows here.
            LinkMessage copy;
            Assert.AreEqual(LinkRead.Ok, LinkMessages.Read(LinkMessages.Write(message), out copy));
            sent.Add(copy);
            return true;
        }

        bool Run(long ms)
        {
            bool ok = true;
            for (long end = now + ms; now < end; now += 50)
            {
                hub.Tick(now, Utc + now);
                ok &= sync.Tick(now, Utc + now);
            }
            return ok;
        }

        /// <summary>A link on which the PC holds just what the headset does.</summary>
        void GoLive()
        {
            sync.Start(Send, Offset, Utc + now);
            Say(new ManifestMessage { Docs = sent.OfType<ManifestMessage>().Last().Docs });
            Run(100);
            Say(new DoneMessage());
            sent.Clear();
        }

        void Say(LinkMessage message) { sync.Receive(message, Utc + now); }

        void SayDocs(params LinkDocument[] docs) { Say(new DocsMessage { Seq = 9, Docs = docs.ToList() }); }

        static LinkDocument Doc(string id, long t, JObject body)
        {
            return new LinkDocument { Id = id, Rev = new Revision(t, Pc), Body = body };
        }

        static LinkDocument Gone(string id, long t)
        {
            return new LinkDocument { Id = id, Rev = new Revision(t, Pc), Deleted = true };
        }

        static JObject Notes(string id, string name, params string[] lines)
        {
            return HudDocuments.Write(new NoteList
                { Id = id, Name = name, Lines = lines.Select(text => new NoteLine { Text = text }).ToList() });
        }

        List<LinkDocument> SentDocs() { return sent.OfType<DocsMessage>().SelectMany(m => m.Docs).ToList(); }

        List<RejectedDocument> SentRejects() { return sent.OfType<RejectMessage>().SelectMany(m => m.Docs).ToList(); }

        // ---- Starting

        [Test]
        public void TheFirstIndexGivesDefaultsZeroAndTheWearersOwnNow()
        {
            NoteList list = content.State.Notes.Lists[0];
            list.Lines.Add(new NoteLine { Text = "mine" });
            content.Profiles.Save(MakeProfile("own"));
            Assert.IsEmpty(edits.Index.Docs, "nothing before the clock is measured");

            sync.Start(Send, Offset, Utc);
            Dictionary<string, Revision> manifest = sent.OfType<ManifestMessage>().Single().Docs;
            Assert.AreEqual(LinkNow, manifest["notes/" + list.Id].T);
            Assert.AreEqual(LinkNow, manifest["profile/own"].T);
            Assert.AreEqual(0, manifest["timer"].T);
            Assert.IsFalse(manifest.ContainsKey("profile/desk"), "an untouched shipped profile is no document");
        }

        [Test]
        public void SendsWhatThePcLacksAndThenDone()
        {
            sync.Start(Send, Offset, Utc);
            int count = edits.Index.Docs.Count;
            Say(new ManifestMessage());
            Run(500);
            Assert.AreEqual(count, SentDocs().Count);
            Assert.AreEqual(count, ((DoneMessage)sent.Last()).Count);
            Assert.AreEqual(0, sync.LastSyncUtcMs);

            Say(new DoneMessage());
            foreach (DocsMessage message in sent.OfType<DocsMessage>().ToList()) Say(new AckMessage { Seq = message.Seq });
            Assert.IsTrue(sync.IsLive);
            Assert.AreEqual(Utc + now, sync.LastSyncUtcMs);
        }

        [Test]
        public void AnEditMadeWithAWrongClockGoesOutUnderAUsableRevision()
        {
            GoLive();
            content.State.Use24Hour = !content.State.Use24Hour;
            edits.MarkState();
            hub.TakeEdits(Utc + 3600000);
            sent.Clear();

            sync.Start(Send, Offset, Utc + now);
            Dictionary<string, Revision> held = sent.OfType<ManifestMessage>().Single().Docs;
            Assert.AreEqual(Utc + 3600000 + Offset, held["prefs"].T);
            held["prefs"] = new Revision(LinkNow + 5, Pc);
            var expected = new Revision(LinkNow + 6, edits.Index.DeviceId);
            Say(new ManifestMessage { Docs = held });
            Run(100);
            LinkDocument doc = SentDocs().Single();
            Assert.AreEqual("prefs", doc.Id);
            Assert.AreEqual(expected, doc.Rev);
            Assert.AreEqual(expected, edits.Index.Find("prefs").Rev);
        }

        [Test]
        public void AtStartupAnAbsentDocumentIsLostNotDeleted()
        {
            GoLive();
            string id = "notes/" + content.State.Notes.Lists[0].Id;
            content.State.Notes.Lists.RemoveAt(0);
            Create(edits.Index, StoredIndex.Read);
            Assert.IsNull(edits.Index.Find(id));
        }

        [Test]
        public void LostFilesStartAtZero()
        {
            content.State.Use24Hour = false;
            content.Profiles.Save(MakeProfile("own"));
            GoLive();
            Create(edits.Index, StoredIndex.Read, stateLost: true);
            Assert.AreEqual(0, edits.Index.Find("prefs").Rev.T);
            Assert.AreEqual(LinkNow, edits.Index.Find("profile/own").Rev.T, 1000, "profiles have files of their own");

            Create(null, StoredIndex.Unreadable);
            Assert.AreEqual(0, edits.Index.Find("profile/own").Rev.T);
        }

        // ---- Local edits

        [Test]
        public void ALocalEditIsSentOnceAfterAMoment()
        {
            GoLive();
            content.State.Use24Hour = !content.State.Use24Hour;
            edits.MarkState();
            Run(250);
            Assert.IsEmpty(sent);
            Run(250);
            LinkDocument doc = SentDocs().Single();
            Assert.AreEqual("prefs", doc.Id);
            Assert.AreEqual(edits.Index.DeviceId, doc.Rev.D);
            edits.MarkState();
            Run(1000);
            Assert.AreEqual(1, SentDocs().Count, "nothing changed since");
        }

        [Test]
        public void TimerTimesGoOutInThePcsClock()
        {
            GoLive();
            TimerEngine.Start(content.State.Timer, Utc);
            edits.MarkState();
            Run(500);
            Assert.AreEqual(Utc + Offset, (long)SentDocs().Single().Body["anchorUtcMs"]);
        }

        [Test]
        public void ADeleteWhileRunningIsATombstone()
        {
            content.Profiles.Save(MakeProfile("own"));
            GoLive();
            content.Profiles.Delete("own");
            edits.MarkProfiles();
            Run(500);
            LinkDocument doc = SentDocs().Single();
            Assert.AreEqual("profile/own", doc.Id);
            Assert.IsTrue(doc.Deleted);
        }

        [Test]
        public void ACountdownThatEndsLosesToAnEditOnThePc()
        {
            GoLive();
            TimerState timer = content.State.Timer;
            TimerEngine.SetCountdown(timer, 1000, Utc);
            TimerEngine.Start(timer, Utc);
            edits.MarkState();
            hub.TakeEdits(Utc);
            Revision started = edits.Index.Find("timer").Rev;

            TimerEngine.Update(timer, Utc + 90000);
            edits.MarkState();
            hub.TakeEdits(Utc + 90000);
            Assert.AreEqual(started.T + 1, edits.Index.Find("timer").Rev.T);

            TimerEngine.Reset(timer, Utc + 95000);
            edits.MarkState();
            hub.TakeEdits(Utc + 95000);
            Assert.AreEqual(Utc + 95000 + Offset, edits.Index.Find("timer").Rev.T, "the wearer's own act counts in full");
        }

        [Test]
        public void ADefaultModeIsAutomatic()
        {
            var before = new TimerState { DefaultModeKey = "a/" };
            TimerState after = TimerEdits.Copy(before);
            TimerEngine.ApplyDefaultMode(after, "b", "Pomodoro", Utc);
            Assert.IsTrue(TimerEdits.IsAutomatic(before, after, Utc));
            after.Label = "Glue";
            Assert.IsFalse(TimerEdits.IsAutomatic(before, after, Utc));
        }

        // ---- Acknowledgements

        [Test]
        public void AMissingAckIsNoticedAfter30Seconds()
        {
            GoLive();
            content.State.BrightRoom = true;
            edits.MarkState();
            Assert.IsTrue(Run(29000));
            Assert.IsFalse(Run(3000));
        }

        [Test]
        public void ARefusedRevisionIsNotSentAgain()
        {
            GoLive();
            var outgoing = new LinkOutbox(Send, _ => { });
            Revision rev = edits.Index.Find("timer").Rev;
            var refusal = new RejectMessage { Seq = 1 };
            refusal.Docs.Add(new RejectedDocument { Id = "timer", Rev = rev, Code = "limit", Message = "" });
            outgoing.Refuse(refusal);
            outgoing.AddEach(new[] { "timer", "prefs" });
            outgoing.Pump(edits.Index, content.Content, 0);
            Assert.AreEqual("prefs", SentDocs().Single().Id);
            Assert.IsTrue(outgoing.Empty);
        }

        // ---- Pictures

        [Test]
        public void OnlyThePromisedPictureIsAccepted()
        {
            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 1 };
            var queue = new PictureQueue();
            queue.Download("s1", ScanPictureInfo.Of(jpeg));
            Assert.IsTrue(queue.IsExpected("s1", jpeg));
            Assert.IsFalse(queue.IsExpected("s1", new byte[] { 0xFF, 0xD8, 0xFF, 2 }), "another hash");
            Assert.IsFalse(queue.IsExpected("s2", jpeg), "never promised");
            queue.Download("s1", new ScanPictureInfo { Sha256 = ScanPictureInfo.Of(jpeg).Sha256, Bytes = 5 });
            Assert.IsFalse(queue.IsExpected("s1", jpeg), "another size");
        }

        [TestCase(200, PictureAnswer.CheckBytes)]
        [TestCase(404, PictureAnswer.Gone)]
        [TestCase(401, PictureAnswer.TryAgain)]
        [TestCase(429, PictureAnswer.TryAgain)]
        [TestCase(500, PictureAnswer.TryAgain)]
        public void OnlyNotFoundGivesAPictureUp(int status, PictureAnswer answer)
        {
            Assert.AreEqual(answer, PictureQueue.Judge(status));
        }

        [Test]
        public void ADownloadThatKeepsFailingRestsUntilTheNextLink()
        {
            var queue = new PictureQueue();
            queue.Download("s1", new ScanPictureInfo());
            string id;
            bool upload;
            for (int i = 0; i < PictureQueue.MaxAttemptsPerLink; i++)
            {
                Assert.IsTrue(queue.TryNext(out id, out upload), "attempt " + i);
                queue.Retry(id);
            }
            Assert.IsFalse(queue.TryNext(out id, out upload));
            Assert.IsTrue(queue.Lacking.ContainsKey("s1"));

            queue.LinkUp();
            Assert.IsTrue(queue.TryNext(out id, out upload));
            Assert.AreEqual("s1", id);
        }

        [Test]
        public void AFailedDownloadWaitsForTheNextLink()
        {
            var queue = new PictureQueue();
            queue.Download("s1", new ScanPictureInfo());
            queue.Upload(new[] { "s2", "s2" });
            string id;
            bool upload;
            Assert.IsTrue(queue.TryNext(out id, out upload));
            Assert.AreEqual("s1", id);
            Assert.IsFalse(upload);
            Assert.IsTrue(queue.TryNext(out id, out upload));
            Assert.AreEqual("s2", id);
            Assert.IsFalse(queue.TryNext(out id, out upload));

            queue = new PictureQueue(queue.Lacking);
            queue.LinkUp();
            Assert.IsTrue(queue.TryNext(out id, out upload));
            Assert.AreEqual("s1", id);
            queue.Forget("s1");
            queue.LinkUp();
            Assert.IsFalse(queue.TryNext(out id, out upload));
        }
    }
}
