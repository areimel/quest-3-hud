using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>
    /// A PC and a phone linked at once, both played by the test: what reaches which of them. The clock is
    /// in LinkHubClockTests.cs.
    /// </summary>
    public sealed partial class LinkHubTests
    {
        const string PcId = "pc_ffeeddccbbaa9988", PhoneId = "ph_ffeeddccbbaa9988";
        const long Utc = 1798675200000, PcOffset = 5000;

        /// <summary>The far end of one link: keeps what the headset sends it.</summary>
        sealed class FakeLink
        {
            public readonly LinkSync Sync;
            public readonly string Id;
            public readonly List<LinkMessage> Sent = new List<LinkMessage>();

            public FakeLink(LinkSync sync, string id)
            {
                Sync = sync;
                Id = id;
            }

            public bool Send(LinkMessage message)
            {
                // As on the wire, so that nothing the headset changes later shows here.
                LinkMessage copy;
                Assert.AreEqual(LinkRead.Ok, LinkMessages.Read(LinkMessages.Write(message), out copy));
                Sent.Add(copy);
                return true;
            }

            public List<LinkDocument> Docs() { return Sent.OfType<DocsMessage>().SelectMany(m => m.Docs).ToList(); }

            public List<string> Rejects()
            {
                return Sent.OfType<RejectMessage>().SelectMany(m => m.Docs).Select(r => r.Id + " " + r.Code).ToList();
            }

            public Dictionary<string, Revision> Manifest() { return Sent.OfType<ManifestMessage>().Last().Docs; }
        }

        FakeContent content;
        LinkEdits edits;
        LinkHub hub;
        FakeLink pc, phone;
        long now;
        int timeMoves;

        long LinkNow { get { return Utc + now + PcOffset; } }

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
            var index = new SyncIndex();
            index.Normalise();
            var shipped = new ShippedProfiles(Shipped());
            edits = new LinkEdits(index, StoredIndex.Missing, false, shipped, () => content.Content);
            hub = new LinkHub(edits, content, shipped, _ => { });
            timeMoves = 0;
            hub.LinkTimeMoved += () => timeMoves++;
            pc = new FakeLink(hub.Pc, PcId);
            phone = new FakeLink(hub.Phone, PhoneId);
        }

        void Start(FakeLink link, long offsetMs = PcOffset, string[] docKinds = null)
        {
            link.Sync.Start(link.Send, offsetMs, Utc + now, docKinds);
        }

        void Say(FakeLink link, LinkMessage message) { link.Sync.Receive(message, Utc + now); }

        void SayDocs(FakeLink link, params LinkDocument[] docs)
        {
            Say(link, new DocsMessage { Seq = 9, Docs = docs.ToList() });
        }

        bool Run(long ms)
        {
            bool ok = true;
            for (long end = now + ms; now < end; now += 50)
            {
                hub.Tick(now, Utc + now);
                ok &= hub.Pc.Tick(now, Utc + now);
                ok &= hub.Phone.Tick(now, Utc + now);
            }
            return ok;
        }

        /// <summary>A link on which the peer holds just what the headset does.</summary>
        void GoLive(FakeLink link, long offsetMs = PcOffset)
        {
            Start(link, offsetMs);
            Say(link, new ManifestMessage { Docs = link.Manifest() });
            Run(100);
            Say(link, new DoneMessage());
            link.Sent.Clear();
        }

        void GoLiveBoth()
        {
            GoLive(pc);
            GoLive(phone);
            pc.Sent.Clear();
        }

        static LinkDocument Doc(FakeLink from, string id, long t, JObject body)
        {
            return new LinkDocument { Id = id, Rev = new Revision(t, from.Id), Body = body };
        }

        static LinkDocument Gone(FakeLink from, string id, long t)
        {
            return new LinkDocument { Id = id, Rev = new Revision(t, from.Id), Deleted = true };
        }

        static JObject Notes(string id, string name)
        {
            return HudDocuments.Write(new NoteList { Id = id, Name = name });
        }

        static ScanEntry Scan(string id) { return new ScanEntry { Id = id, SavedUtcMs = 5, Label = "cup" }; }

        void ToggleClockStyle()
        {
            content.State.Use24Hour = !content.State.Use24Hour;
            edits.MarkState();
        }

        // ---- Local edits

        [Test]
        public void ALocalEditGoesToBothOnceWithOneRevision()
        {
            GoLiveBoth();
            ToggleClockStyle();
            Run(1000);
            LinkDocument toPc = pc.Docs().Single(), toPhone = phone.Docs().Single();
            Assert.AreEqual("prefs", toPc.Id);
            Assert.AreEqual("prefs", toPhone.Id);
            Assert.AreEqual(toPc.Rev, toPhone.Rev);
            Assert.AreEqual(edits.Index.DeviceId, toPc.Rev.D);
        }

        [Test]
        public void APeerThatWasAwayGetsTheEditThroughItsManifest()
        {
            GoLiveBoth();
            Dictionary<string, Revision> held = edits.Index.Manifest(LinkNow);
            hub.Phone.Stop();
            ToggleClockStyle();
            Run(1000);
            Revision rev = pc.Docs().Single().Rev;
            Assert.IsEmpty(phone.Sent);

            Start(phone);
            Assert.AreEqual(rev, phone.Manifest()["prefs"]);
            Say(phone, new ManifestMessage { Docs = held });
            Run(100);
            Assert.AreEqual(rev, phone.Docs().Single().Rev);
        }

        [Test]
        public void ALocalEditWaitingWhileADocumentArrivesReachesBoth()
        {
            GoLiveBoth();
            ToggleClockStyle();
            SayDocs(phone, Doc(phone, "notes/new", LinkNow, Notes("new", "New")));
            Run(500);
            CollectionAssert.AreEquivalent(new[] { "prefs", "notes/new" }, pc.Docs().Select(d => d.Id));
            CollectionAssert.AreEqual(new[] { "prefs" }, phone.Docs().Select(d => d.Id));
        }

        // ---- Forwarding

        [TestCase(false)]
        [TestCase(true)]
        public void ADocumentGoesOnToTheOtherPeerUnderItsOwnRevision(bool fromPhone)
        {
            GoLiveBoth();
            FakeLink from = fromPhone ? phone : pc, to = fromPhone ? pc : phone;
            LinkDocument arriving = Doc(from, "notes/new", LinkNow, Notes("new", "New"));
            SayDocs(from, arriving);
            Run(500);
            LinkDocument onward = to.Docs().Single();
            Assert.AreEqual("notes/new", onward.Id);
            Assert.AreEqual(arriving.Rev, onward.Rev);
            Assert.AreEqual("New", (string)onward.Body["name"]);
            Assert.IsEmpty(from.Docs(), "never back to the sender");
        }

        [Test]
        public void ATombstoneGoesOnTooAlsoForAnUnknownId()
        {
            content.State.Notes.Apply("spare", "Spare", null);
            GoLiveBoth();
            var rev = new Revision(LinkNow, phone.Id);
            SayDocs(phone, Gone(phone, "notes/spare", rev.T), Gone(phone, "notes/unknown", rev.T));
            Run(500);
            List<LinkDocument> onward = pc.Docs();
            CollectionAssert.AreEquivalent(new[] { "notes/spare", "notes/unknown" }, onward.Select(d => d.Id));
            Assert.IsTrue(onward.All(d => d.Deleted && d.Rev.Equals(rev)));
            Assert.IsEmpty(phone.Docs());
        }

        [Test]
        public void ARepairedNameGoesToBothUnderOneNewRevision()
        {
            GoLiveBoth();
            string taken = content.State.Notes.Lists[0].Name;
            LinkDocument arriving = Doc(phone, "notes/other", LinkNow + 1000, Notes("other", taken));
            SayDocs(phone, arriving);
            Run(500);
            LinkDocument back = phone.Docs().Single(), onward = pc.Docs().Single();
            Assert.AreEqual(taken + " 2", (string)back.Body["name"]);
            Assert.AreEqual(taken + " 2", (string)onward.Body["name"]);
            Assert.AreEqual(back.Rev, onward.Rev);
            Assert.AreEqual(edits.Index.DeviceId, back.Rev.D);
            Assert.Greater(Revision.Compare(back.Rev, arriving.Rev), 0);
        }

        [Test]
        public void ARefusedDeleteGoesBackToBoth()
        {
            Profile changed = MakeProfile("desk");
            changed.Name = "Mine";
            content.Profiles.Save(changed);
            GoLiveBoth();
            SayDocs(phone, Gone(phone, "profile/desk", LinkNow));
            Run(500);
            LinkDocument back = phone.Docs().Single(), onward = pc.Docs().Single();
            Assert.IsFalse(back.Deleted);
            Assert.IsFalse(onward.Deleted);
            Assert.AreEqual(back.Rev, onward.Rev);
            Assert.AreEqual(edits.Index.DeviceId, back.Rev.D);
        }

        [Test]
        public void IgnoredAndRefusedDocumentsGoNowhere()
        {
            GoLiveBoth();
            JObject bad = HudDocuments.Write(content.State.Timer, 0);
            bad["mode"] = "Sideways";
            NoteList list = content.State.Notes.Lists[0];
            string id = "notes/" + list.Id;
            SayDocs(phone, Doc(phone, "timer", LinkNow, bad),
                new LinkDocument { Id = id, Rev = edits.Index.Find(id).Rev, Body = Notes(list.Id, list.Name) });
            Run(500);
            CollectionAssert.AreEqual(new[] { "timer invalid" }, phone.Rejects());
            Assert.IsEmpty(pc.Sent);
        }

        // ---- What a phone serves

        [Test]
        public void APhoneIsNeverToldOfAScan()
        {
            content.Catalog.Entries.Add(Scan("s1"));
            Start(phone);
            Assert.IsNotNull(edits.Index.Find("scan/s1"));
            CollectionAssert.DoesNotContain(phone.Manifest().Keys, "scan/s1");
            Say(phone, new ManifestMessage());
            Run(500);
            CollectionAssert.Contains(phone.Docs().Select(d => d.Id), "prefs");
            CollectionAssert.DoesNotContain(phone.Docs().Select(d => d.Id), "scan/s1");

            GoLive(pc);
            phone.Sent.Clear();
            content.Catalog.Find("s1").Notes = "mine";
            edits.MarkScan("s1");
            Run(500);
            Assert.AreEqual("scan/s1", pc.Docs().Single().Id);
            Assert.IsEmpty(phone.Docs());
        }

        [Test]
        public void AScanFromAPhoneIsRefused()
        {
            content.Catalog.Entries.Add(Scan("s1"));
            GoLiveBoth();
            SayDocs(phone, Doc(phone, "scan/s2", LinkNow, HudDocuments.Write(Scan("s2"), null)),
                Gone(phone, "scan/s1", LinkNow));
            Run(500);
            CollectionAssert.AreEquivalent(new[] { "scan/s2 unknown-kind", "scan/s1 unknown-kind" }, phone.Rejects());
            CollectionAssert.AreEqual(new[] { "s1" }, content.Catalog.Entries.Select(e => e.Id));
            Assert.IsNull(edits.Index.Find("scan/s2"));
            Assert.IsFalse(edits.Index.Find("scan/s1").Deleted);
            Assert.IsEmpty(pc.Sent);
        }

        [Test]
        public void APhoneCannotAskForPictures()
        {
            var wanted = new List<string>();
            hub.Phone.PicturesWanted += ids => wanted.AddRange(ids);
            GoLive(phone);
            Say(phone, new PicturesWantMessage { Ids = new List<string> { "s1" } });
            Assert.IsEmpty(wanted);
        }

        [Test]
        public void APhoneCanServeLessButNotMore()
        {
            content.Catalog.Entries.Add(Scan("s1"));
            Start(phone, PcOffset, new[] { "timer" });
            CollectionAssert.AreEqual(new[] { "timer" }, phone.Manifest().Keys);
            Start(phone, PcOffset, new[] { "timer", "scan" });
            CollectionAssert.AreEqual(new[] { "timer" }, phone.Manifest().Keys);
        }

        // ---- Repair and stopping

        [Test]
        public void APhonesManifestLeavesAScanFromTheFutureAlone()
        {
            content.Catalog.Entries.Add(Scan("s1"));
            GoLiveBoth();
            var far = new Revision(LinkNow + 3600000, edits.Index.DeviceId);
            edits.Index.Accept("scan/s1", far, false, edits.HashOf("scan/s1"));
            hub.Phone.Stop();
            Start(phone);
            Say(phone, new ManifestMessage { Docs = phone.Manifest() });
            Assert.AreEqual(far, edits.Index.Find("scan/s1").Rev);
            Assert.IsTrue(Run(100));
        }

        [Test]
        public void ARevisionRepairedForOnePeerRestartsTheOther()
        {
            GoLiveBoth();
            var far = new Revision(LinkNow + 3600000, pc.Id);      // both got it from a PC with a wrong clock
            edits.Index.Accept("prefs", far, false, edits.HashOf("prefs"));
            hub.Phone.Stop();
            Start(phone);
            var held = new Dictionary<string, Revision>(phone.Manifest());
            held.Remove("prefs");
            Say(phone, new ManifestMessage { Docs = held });
            Assert.IsFalse(hub.Pc.Tick(now, Utc + now));
            Assert.AreEqual(LinkErrors.Internal, hub.Pc.FailCode);
            Assert.IsTrue(hub.Phone.Tick(now, Utc + now));

            hub.Pc.Stop();
            pc.Sent.Clear();
            Start(pc);
            // The PC repairs its own copy against the manifest, lists the result and sends it.
            Revision repaired = Revision.Repaired(far, pc.Manifest()["prefs"], LinkNow, pc.Id);
            var mine = new Dictionary<string, Revision>(pc.Manifest());
            mine["prefs"] = repaired;
            Say(pc, new ManifestMessage { Docs = mine });
            SayDocs(pc, new LinkDocument { Id = "prefs", Rev = repaired, Body = HudDocuments.WritePrefs(content.State) });
            Assert.IsTrue(Run(500));
            Assert.AreEqual(repaired, edits.Index.Find("prefs").Rev);
            Assert.AreEqual(repaired, phone.Docs().Last().Rev);
            Assert.Less(Revision.Compare(repaired, far), 0);
        }

        [Test]
        public void OneLinkStoppingLeavesTheOtherAlone()
        {
            GoLiveBoth();
            ToggleClockStyle();
            hub.TakeEdits(Utc + now);
            hub.Pc.Stop();
            Assert.IsFalse(hub.Pc.IsUp);
            Assert.IsTrue(hub.Phone.IsUp && hub.Phone.IsLive);
            Run(100);
            Assert.AreEqual("prefs", phone.Docs().Single().Id);
            Assert.IsEmpty(pc.Sent);
        }
    }
}
