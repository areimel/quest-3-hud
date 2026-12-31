using System;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class SyncIndexTests
    {
        const string Headset = "hs_0011223344556677";
        const string Pc = "pc_ffeeddccbbaa9988";

        static SyncIndex NewIndex()
        {
            var index = new SyncIndex();
            index.Normalise();
            return index;
        }

        [Test]
        public void APhonesRevisionIsAccepted()
        {
            Assert.AreEqual(IncomingDecision.Apply,
                NewIndex().Classify("timer", new Revision(1, "ph_ffeeddccbbaa9988"), 900));
        }

        [Test]
        public void IdsThatAreNotIncludedAreNeitherListedRepairedNorSent()
        {
            SyncIndex index = NewIndex();
            const long now = 1798675200000, far = now + 3600000;
            index.Accept("scan/a1", new Revision(far, Headset), false, "a");
            index.Accept("scan/old", new Revision(1, Headset), true, "");
            index.Accept("timer", new Revision(far, Headset), false, "b");
            Predicate<string> noScans = id => !id.StartsWith("scan/", StringComparison.Ordinal);
            var nothing = new Dictionary<string, Revision>();

            CollectionAssert.AreEqual(new[] { "timer" }, index.Manifest(now, noScans).Keys);
            Assert.IsNull(index.Find("scan/old"), "old tombstones go whether listed or not");
            Assert.AreEqual(1, index.RepairFuture(nothing, now, Headset, noScans));
            Assert.AreEqual(far, index.Find("scan/a1").Rev.T);
            CollectionAssert.AreEqual(new[] { "timer" }, index.Missing(nothing, noScans));
        }

        [Test]
        public void OnlyAChangedHashMakesARevision()
        {
            SyncIndex index = NewIndex();
            Assert.IsTrue(index.Observe("timer", "a", 100, Headset));
            Assert.IsFalse(index.Observe("timer", "a", 200, Headset));
            Assert.AreEqual(100, index.Find("timer").Rev.T);
            Assert.IsTrue(index.Observe("timer", "b", 200, Headset));
            Assert.AreEqual(200, index.Find("timer").Rev.T);
        }

        [Test]
        public void AnAppliedDocumentDoesNotEcho()
        {
            SyncIndex index = NewIndex();
            index.Accept("notes/bench", new Revision(50, Pc), false, "read-back");
            Assert.IsFalse(index.Observe("notes/bench", "read-back", 900, Headset));
            Assert.AreEqual(new Revision(50, Pc), index.Find("Notes/BENCH").Rev);
            Assert.IsFalse(index.ShouldApply("notes/bench", new Revision(50, Pc), 900));
            Assert.IsTrue(index.ShouldApply("notes/bench", new Revision(51, Pc), 900));
            Assert.IsTrue(index.ShouldApply("notes/other", new Revision(0, Pc), 900));
        }

        [Test]
        public void AFarFutureRevisionAndABadIdAreInvalid()
        {
            SyncIndex index = NewIndex();
            const long now = 1798675200000;
            long edge = now + Revision.MaxFutureSkewMs;
            Assert.AreEqual(IncomingDecision.Apply, index.Classify("timer", new Revision(edge, Pc), now));
            Assert.AreEqual(IncomingDecision.Invalid, index.Classify("timer", new Revision(edge + 1, Pc), now));
            Assert.AreEqual(IncomingDecision.Invalid, index.Classify("chat/1", new Revision(1, Pc), now));
            Assert.AreEqual(IncomingDecision.Invalid,
                index.Classify("timer", new Revision(Revision.MaxTime + 1, Pc), Revision.MaxTime + 1));
            index.Accept("timer", new Revision(5, Pc), false, "a");
            Assert.AreEqual(IncomingDecision.Ignore, index.Classify("timer", new Revision(5, Pc), now));
            Assert.IsNull(index.Find("chat/1"));
        }

        [TestCase("")]
        [TestCase("nobody")]
        [TestCase("pc_FFEEDDCCBBAA9988")]
        [TestCase("hs_0011")]
        public void ARevisionThatNamesNoDeviceIsInvalid(string device)
        {
            Assert.AreEqual(IncomingDecision.Invalid,
                NewIndex().Classify("timer", new Revision(1, device), 900));
        }

        [Test]
        public void AKeyTakesTheSpellingOfTheDocumentStoredLast()
        {
            SyncIndex index = NewIndex();
            index.Accept("profile/Foo", new Revision(5, Pc), true, "");
            Assert.IsTrue(index.Observe("profile/foo", "a", 10, Headset));
            CollectionAssert.AreEqual(new[] { "profile/foo" }, index.Docs.Keys);
            index.Accept("profile/FOO", new Revision(20, Pc), false, "a");
            CollectionAssert.AreEqual(new[] { "profile/FOO" }, index.Manifest(30).Keys);
        }

        [Test]
        public void OnlyFutureRevisionsThePcWouldRefuseAreReplaced()
        {
            SyncIndex index = NewIndex();
            const long now = 1798675200000, far = now + 3600000;
            index.Accept("notes/lacking", new Revision(far, Headset), false, "a");
            index.Accept("notes/shared", new Revision(far, Headset), false, "b");
            index.Accept("notes/gone", new Revision(far, Headset), true, "");
            index.Accept("timer", Revision.Untouched(Headset), false, "c");
            var remote = new Dictionary<string, Revision>
            {
                { "notes/SHARED", new Revision(far, Headset) },
                { "notes/gone", new Revision(now + 5, Pc) }
            };

            Assert.AreEqual(2, index.RepairFuture(remote, now, Headset));
            Assert.AreEqual(new Revision(now, Headset), index.Find("notes/lacking").Rev);
            Assert.AreEqual("a", index.Find("notes/lacking").Hash);
            Assert.AreEqual(new Revision(far, Headset), index.Find("notes/shared").Rev);
            Assert.AreEqual(new Revision(now + 6, Headset), index.Find("notes/gone").Rev);
            Assert.IsTrue(index.Find("notes/gone").Deleted);
            Assert.IsTrue(index.Find("timer").Rev.IsUntouched);
            CollectionAssert.AreEqual(new[] { "notes/lacking", "timer", "notes/gone" }, index.Missing(remote));
        }

        [Test]
        public void TombstonesComeOnlyFromDeletesOfKnownDocuments()
        {
            SyncIndex index = NewIndex();
            Assert.IsFalse(index.ObserveDelete("notes/bench", 10, Headset));
            index.Observe("notes/bench", "a", 100, Headset);
            index.Observe("scan/a1", "b", 100, Headset);
            CollectionAssert.AreEqual(new[] { "scan/a1" }, index.DropMissing(new[] { "notes/bench" }));
            Assert.IsNull(index.Find("scan/a1"));

            Assert.IsTrue(index.ObserveDelete("notes/bench", 50, Headset));
            Assert.IsFalse(index.ObserveDelete("notes/bench", 60, Headset));
            Assert.AreEqual(101, index.Find("notes/bench").Rev.T);
            Assert.IsEmpty(index.DropMissing(new string[0]));
            Assert.IsTrue(index.Observe("notes/bench", "a", 120, Headset), "made again after the delete");
            Assert.IsFalse(index.Find("notes/bench").Deleted);
        }

        [Test]
        public void ARefusedDeleteIsRestampedAfterTheTombstone()
        {
            SyncIndex index = NewIndex();
            index.Accept("profile/desk", new Revision(10, Headset), false, "a");
            Revision next = index.Restamp("profile/desk", new Revision(40, Pc), 20, Headset, "a");
            Assert.AreEqual(new Revision(41, Headset), next);
            Assert.AreEqual(next, index.Find("profile/desk").Rev);
        }

        [Test]
        public void LiveDocumentsAreSentBeforeTombstones()
        {
            SyncIndex index = NewIndex();
            index.Accept("profile/old", new Revision(5, Headset), true, "");
            index.Accept("scan/a1", new Revision(5, Headset), false, "");
            index.Accept("timer", new Revision(5, Headset), false, "");
            CollectionAssert.AreEqual(new[] { "timer", "scan/a1", "profile/old" },
                index.Missing(new Dictionary<string, Revision>()));
            CollectionAssert.AreEqual(new[] { "scan/a1", "profile/old" },
                index.Missing(new Dictionary<string, Revision> { { "timer", new Revision(5, Headset) } }));
        }

        [Test]
        public void OldAndSurplusTombstonesAreDropped()
        {
            SyncIndex index = NewIndex();
            long now = SyncIndex.TombstoneLifetimeMs + 10000;
            index.Accept("scan/old", new Revision(1, Headset), true, "");
            index.Accept("scan/live", new Revision(1, Headset), false, "");
            for (int i = 0; i <= SyncIndex.MaxTombstones; i++)
                index.Accept("scan/t" + i, new Revision(now - 5000 + i, Headset), true, "");

            Assert.AreEqual(2, index.PruneTombstones(now));
            Assert.IsNull(index.Find("scan/old"));
            Assert.IsNull(index.Find("scan/t0"), "the oldest beyond the limit");
            Assert.IsNotNull(index.Find("scan/live"));
        }

        [Test]
        public void BuildingTheManifestDropsExpiredTombstones()
        {
            SyncIndex index = NewIndex();
            index.Accept("scan/old", new Revision(1, Headset), true, "");
            index.Accept("timer", new Revision(1, Headset), false, "");
            CollectionAssert.AreEqual(new[] { "timer" }, index.Manifest(SyncIndex.TombstoneLifetimeMs + 2).Keys);
        }

        [Test]
        public void SurvivesSavingAndLoading()
        {
            SyncIndex index = NewIndex();
            index.ClockOffsetMs = -1234;
            index.Observe("notes/to-do", SyncIndex.HashOf("{}"), 100, index.DeviceId);

            SyncIndex read;
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(index), out read));
            read.Normalise();
            Assert.AreEqual(index.DeviceId, read.DeviceId);
            Assert.AreEqual(-1234, read.ClockOffsetMs);
            Assert.AreEqual(index.Find("notes/to-do").Rev, read.Find("NOTES/TO-DO").Rev);
            Assert.IsFalse(read.Observe("notes/to-do", SyncIndex.HashOf("{}"), 200, read.DeviceId));
        }

        [Test]
        public void NormaliseMakesAnIdAndDropsBrokenEntries()
        {
            var index = new SyncIndex { Docs = new Dictionary<string, SyncEntry>() };
            index.Docs["nonsense"] = new SyncEntry { Rev = new Revision(1, Pc) };
            index.Docs["timer"] = new SyncEntry();
            index.Docs["prefs"] = new SyncEntry { Rev = new Revision(1, Pc), Hash = null };
            index.Normalise();
            Assert.IsTrue(LinkProof.IsDeviceId(index.DeviceId, LinkProof.HeadsetPrefix));
            CollectionAssert.AreEqual(new[] { "prefs" }, index.Docs.Keys);
        }
    }
}
