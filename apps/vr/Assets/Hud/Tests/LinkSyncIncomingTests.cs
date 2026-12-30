using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>What becomes of documents from the PC: applied, repaired, refused or sent back.</summary>
    public sealed partial class LinkSyncTests
    {
        [Test]
        public void AnArrivingListIsAppliedOnceAndNotSentBack()
        {
            GoLive();
            SayDocs(Doc("notes/new", LinkNow, Notes("new", "New", "one")));
            Assert.AreEqual("one", content.State.Notes.Resolve("new").Lines[0].Text);
            Assert.AreEqual(9, ((AckMessage)sent.Single()).Seq);
            Assert.AreEqual(1, content.Redraws);
            edits.MarkState();
            Run(1000);
            Assert.IsEmpty(SentDocs());
            Assert.AreEqual(Pc, edits.Index.Find("notes/new").Rev.D);
        }

        [Test]
        public void AWaitingLocalEditIsNotWipedOutByAnOlderDocument()
        {
            GoLive();
            now = 10000;
            NoteList list = content.State.Notes.Lists[0];
            list.Lines.Clear();
            list.Lines.Add(new NoteLine { Text = "typed just now" });
            edits.MarkState();
            SayDocs(Doc("notes/" + list.Id, LinkNow - 5000, Notes(list.Id, list.Name, "from the PC")));
            Assert.AreEqual("typed just now", list.Lines[0].Text);
            Run(100);
            Assert.AreEqual("notes/" + list.Id, SentDocs().Single().Id);
        }

        [Test]
        public void AClashingListNameIsRepairedAndSentBack()
        {
            GoLive();
            string taken = content.State.Notes.Lists[0].Name;
            var arriving = new Revision(LinkNow + 1000, Pc);
            SayDocs(new LinkDocument { Id = "notes/other", Rev = arriving, Body = Notes("other", taken, "x") });
            Run(100);
            LinkDocument back = SentDocs().Single();
            Assert.AreEqual(taken + " 2", (string)back.Body["name"]);
            Assert.Greater(Revision.Compare(back.Rev, arriving), 0);
        }

        void HoldAlphaAndBeta()
        {
            content.State.Notes.Apply("alpha", "Alpha", null);
            content.State.Notes.Apply("beta", "Beta", null);
            GoLive();
        }

        string ListName(string id) { return content.State.Notes.Lists.Single(l => l.Id == id).Name; }

        [Test]
        public void ANameFreedByARenameInTheSameMessageCanBeTaken()
        {
            HoldAlphaAndBeta();
            SayDocs(Doc("notes/alpha", LinkNow + 1, Notes("alpha", "Beta")),
                Doc("notes/beta", LinkNow + 1, Notes("beta", "Gamma")));
            Run(100);
            Assert.AreEqual("Beta", ListName("alpha"));
            Assert.AreEqual("Gamma", ListName("beta"));
            Assert.IsEmpty(SentDocs());
            Assert.IsEmpty(SentRejects());
            Assert.AreEqual(Pc, edits.Index.Find("notes/alpha").Rev.D);
        }

        [Test]
        public void ANameFreedByADeleteInTheSameMessageCanBeTaken()
        {
            HoldAlphaAndBeta();
            SayDocs(Gone("notes/beta", LinkNow + 1), Doc("notes/alpha", LinkNow + 1, Notes("alpha", "Beta")));
            Run(100);
            Assert.AreEqual("Beta", ListName("alpha"));
            Assert.IsFalse(content.State.Notes.Lists.Any(l => l.Id == "beta"));
            Assert.IsTrue(edits.Index.Find("notes/beta").Deleted);
            Assert.IsEmpty(SentDocs());
        }

        [Test]
        public void TwoListsOfOneMessageThatClashAreRepaired()
        {
            HoldAlphaAndBeta();
            SayDocs(Doc("notes/alpha", LinkNow + 1, Notes("alpha", "Same")),
                Doc("notes/beta", LinkNow + 1, Notes("beta", "same")));
            Run(100);
            Assert.AreEqual("Same", ListName("alpha"));
            Assert.AreEqual("same 2", ListName("beta"));
            Assert.AreEqual("notes/beta", SentDocs().Single().Id);
        }

        [Test]
        public void ABadDocumentIsRefusedAndTheRestApplied()
        {
            GoLive();
            JObject bad = HudDocuments.Write(content.State.Timer, 0);
            bad["mode"] = "Sideways";
            SayDocs(Doc("timer", LinkNow, bad), Doc("chat/1", LinkNow, new JObject()), Gone("weather", LinkNow),
                Doc("notes/far", LinkNow + Revision.MaxFutureSkewMs + 1, Notes("far", "Far")),
                Doc("notes/new", LinkNow, Notes("new", "New")));
            CollectionAssert.AreEquivalent(new[]
            {
                "timer invalid", "chat/1 unknown-kind", "weather invalid", "notes/far invalid"
            }, SentRejects().Select(r => r.Id + " " + r.Code));
            Assert.IsInstanceOf<AckMessage>(sent.Last());
            Assert.IsNotNull(content.State.Notes.Resolve("new"));
            Assert.IsNull(edits.Index.Find("notes/far"));
        }

        [Test]
        public void ADocumentThatCannotBeSavedIsRefused()
        {
            GoLive();
            content.DiskFull = true;
            SayDocs(Doc("profile/own", LinkNow, HudDocuments.Write(MakeProfile("own"))));
            Assert.AreEqual(RejectCodes.StorageFailed, SentRejects().Single().Code);
            Assert.IsNull(edits.Index.Find("profile/own"));
        }

        [Test]
        public void ShippedProfilesAndTheLastListAreKept()
        {
            Profile changed = MakeProfile("desk");
            changed.Name = "Mine";
            content.Profiles.Save(changed);
            GoLive();
            while (content.State.Notes.Lists.Count > 1) content.State.Notes.Lists.RemoveAt(1);
            edits.MarkState();
            sync.TakeEdits(Utc);
            Run(100);
            sent.Clear();

            string last = "notes/" + content.State.Notes.Lists[0].Id;
            SayDocs(Gone("profile/desk", LinkNow), Gone(last, LinkNow));
            Run(100);
            CollectionAssert.AreEquivalent(new[] { "profile/desk", last }, SentDocs().Select(d => d.Id));
            Assert.IsTrue(SentDocs().All(d => !d.Deleted && d.Rev.D == edits.Index.DeviceId));
            Assert.IsEmpty(SentRejects());
        }

        [Test]
        public void ADeleteOfSomethingNeverHeldIsRemembered()
        {
            GoLive();
            string[] ids = { "profile/unknown", "notes/unknown", "scan/unknown" };
            Revision rev = Gone("notes/unknown", LinkNow).Rev;
            SayDocs(ids.Select(id => Gone(id, rev.T)).ToArray());
            foreach (string id in ids)
            {
                Assert.IsTrue(edits.Index.Find(id).Deleted, id);
                Assert.AreEqual(rev, edits.Index.Manifest(LinkNow)[id], "the PC sees it has arrived");
            }

            SayDocs(Doc("notes/unknown", rev.T - 1, Notes("unknown", "Old")));
            Assert.IsNull(content.State.Notes.Resolve("unknown"), "an older edit does not bring it back");
            Run(100);
            Assert.IsEmpty(SentDocs());
            Assert.IsEmpty(SentRejects());
        }

        [Test]
        public void ADeleteOfAnUntouchedShippedProfileIsIgnored()
        {
            GoLive();
            SayDocs(Gone("profile/desk", LinkNow));
            Run(100);
            CollectionAssert.Contains(content.Profiles.Ids, "desk");
            Assert.IsNull(edits.Index.Find("profile/desk"));
            Assert.IsEmpty(SentDocs());
            Assert.IsInstanceOf<AckMessage>(sent.Single());
        }

        [Test]
        public void ADeletedProfileGoesAndTheActiveOneChangesOnce()
        {
            content.Profiles.Save(MakeProfile("own"));
            content.State.ActiveProfileId = "own";
            GoLive();
            JObject prefs = HudDocuments.WritePrefs(content.State);
            prefs["activeProfileId"] = "desk";
            SayDocs(Doc("prefs", LinkNow + 1, prefs), Gone("profile/own", LinkNow + 1));
            Assert.AreEqual("desk", content.State.ActiveProfileId);
            CollectionAssert.DoesNotContain(content.Profiles.Ids, "own");
            Assert.IsTrue(edits.Index.Find("profile/own").Deleted);
            Assert.AreEqual(1, content.Redraws);
            edits.MarkState();
            edits.MarkProfiles();
            Run(1000);
            Assert.IsEmpty(SentDocs());
        }

        [Test]
        public void PrefsNamingAnUnknownProfileComeBackCorrected()
        {
            GoLive();
            JObject prefs = HudDocuments.WritePrefs(content.State);
            prefs["activeProfileId"] = "nowhere";
            prefs["brightRoom"] = true;
            SayDocs(Doc("prefs", LinkNow, prefs));
            Run(100);
            Assert.IsTrue(content.State.BrightRoom);
            Assert.AreEqual("desk", (string)SentDocs().Single().Body["activeProfileId"]);
        }

        [Test]
        public void AResetFromThePcLeavesTheShippedProfile()
        {
            Profile changed = MakeProfile("desk");
            changed.Name = "Mine";
            content.Profiles.Save(changed);
            GoLive();
            SayDocs(Doc("profile/desk", LinkNow + 1, HudDocuments.Write(MakeProfile("desk"))));
            Assert.AreEqual("desk", content.Profiles.Get("desk").Name);
            Assert.AreEqual(Pc, edits.Index.Find("profile/desk").Rev.D);
        }

        static ScanEntry Scan(string id, long saved)
        {
            return new ScanEntry { Id = id, SavedUtcMs = saved, Label = "cup" };
        }

        [Test]
        public void AScanTooOldToKeepIsDeletedOnThePcToo()
        {
            for (int i = ScanCatalog.MaxEntries; i >= 1; i--) content.Catalog.Entries.Add(Scan("s" + i, 1000 + i));
            GoLive();
            SayDocs(Doc("scan/old", LinkNow, HudDocuments.Write(Scan("old", 5), null)));
            Run(100);
            LinkDocument back = SentDocs().Single();
            Assert.AreEqual("scan/old", back.Id);
            Assert.IsTrue(back.Deleted);
        }

        [Test]
        public void TheScansOfAMessageAreSavedOnce()
        {
            GoLive();
            SayDocs(Doc("scan/s1", LinkNow, HudDocuments.Write(Scan("s1", 5), null)),
                Doc("scan/s2", LinkNow, HudDocuments.Write(Scan("s2", 6), null)));
            Assert.AreEqual(1, content.ScanSaves);
            Assert.IsNotNull(edits.Index.Find("scan/s1"));
            Assert.IsNotNull(edits.Index.Find("scan/s2"));
            Assert.IsEmpty(SentRejects());
        }

        [Test]
        public void ScansThatCouldNotBeSavedAreRefusedAndTakenBack()
        {
            content.Catalog.Entries.Add(Scan("held", 1));
            GoLive();
            Revision before = edits.Index.Find("scan/held").Rev;
            content.ScanSaveFails = true;
            SayDocs(Doc("scan/s1", LinkNow + 1, HudDocuments.Write(Scan("s1", 5), null)), Gone("scan/held", LinkNow + 1));

            CollectionAssert.AreEquivalent(new[] { "scan/s1 storage-failed", "scan/held storage-failed" },
                SentRejects().Select(r => r.Id + " " + r.Code));
            CollectionAssert.AreEqual(new[] { "held" }, content.Catalog.Entries.Select(e => e.Id));
            Assert.IsNull(edits.Index.Find("scan/s1"));
            Assert.AreEqual(before, edits.Index.Find("scan/held").Rev);
            Assert.IsFalse(edits.Index.Find("scan/held").Deleted);
        }

        [Test]
        public void AnAlertsFinishTimeSurvivesASmallClockDifference()
        {
            var present = new TimerState { AlertPending = true, AlertDueUtcMs = 500000 };
            var near = new TimerState { AlertPending = true, AlertDueUtcMs = 500000 + TimerEdits.AlertJitterMs };
            TimerEdits.KeepAlertDue(present, near);
            Assert.AreEqual(500000, near.AlertDueUtcMs);

            var other = new TimerState { AlertDueUtcMs = 500001 + TimerEdits.AlertJitterMs };
            TimerEdits.KeepAlertDue(present, other);
            Assert.AreEqual(500001 + TimerEdits.AlertJitterMs, other.AlertDueUtcMs);

            var none = new TimerState();
            TimerEdits.KeepAlertDue(new TimerState { AlertDueUtcMs = 500 }, none);
            Assert.AreEqual(0, none.AlertDueUtcMs);
        }

        [Test]
        public void ANewScanAsksForItsPicture()
        {
            GoLive();
            var asked = new List<string>();
            sync.PictureMissing += (id, info) => asked.Add(id + " " + info.Bytes);
            var picture = new ScanPictureInfo { Sha256 = new string('a', 64), Bytes = 12 };
            SayDocs(Doc("scan/s1", LinkNow, HudDocuments.Write(Scan("s1", 5), picture)));
            CollectionAssert.AreEqual(new[] { "s1 12" }, asked);

            Revision before = edits.Index.Find("scan/s1").Rev;
            sync.PictureStored("s1", Utc);
            Assert.AreEqual(before, edits.Index.Find("scan/s1").Rev);
        }
    }
}
