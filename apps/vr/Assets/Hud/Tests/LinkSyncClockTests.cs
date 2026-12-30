using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>
    /// What survives a kill between saving the content and the index, and what a moved clock sends again.
    /// </summary>
    public sealed partial class LinkSyncTests
    {
        [Test]
        public void AnEditMissedByTheIndexOnlyBeatsWhatItWasBasedOn()
        {
            content.State.BrightRoom = true;
            GoLive();
            Revision before = edits.Index.Find("prefs").Rev;
            content.State.Use24Hour = !content.State.Use24Hour;
            content.Profiles.Save(MakeProfile("own"));      // saved, but the index was not
            now = 60000;
            Create(edits.Index, StoredIndex.Read);
            Assert.AreEqual(new Revision(before.T + 1, edits.Index.DeviceId), edits.Index.Find("prefs").Rev);
            Assert.AreEqual(1, edits.Index.Find("profile/own").Rev.T, "nothing to base it on");
            Assert.AreEqual(0, edits.Index.Find("timer").Rev.T);
            Assert.IsTrue(edits.Index.ShouldApply("prefs", new Revision(before.T + 2, Pc), LinkNow), "a later PC edit");
        }

        [Test]
        public void ADeleteAsksForTheIndexToBeSavedAtOnce()
        {
            content.Profiles.Save(MakeProfile("own"));
            GoLive();
            content.State.BrightRoom = true;
            edits.MarkState();
            sync.TakeEdits(Utc);
            Assert.IsFalse(edits.TombstoneUnsaved);
            content.Profiles.Delete("own");
            edits.MarkProfiles();
            sync.TakeEdits(Utc);
            Assert.IsTrue(edits.TombstoneUnsaved);
        }

        [Test]
        public void AMovedClockResendsARunningTimer()
        {
            GoLive();
            TimerEngine.Start(content.State.Timer, Utc);
            edits.MarkState();
            Run(500);
            Revision started = edits.Index.Find("timer").Rev;
            sent.Clear();

            sync.SetOffset(Offset + TimerEdits.AlertJitterMs);
            Run(100);
            Assert.IsEmpty(sent, "jitter");

            sync.SetOffset(Offset + 60000);
            Run(100);
            LinkDocument doc = SentDocs().Single();
            Assert.AreEqual("timer", doc.Id);
            Assert.AreEqual(new Revision(started.T + 1, edits.Index.DeviceId), doc.Rev);
            Assert.AreEqual(Utc + Offset + 60000, (long)doc.Body["anchorUtcMs"]);
        }

        [Test]
        public void AClockThatMovedBetweenLinksRestampsTheTimerForTheManifest()
        {
            GoLive();
            TimerEngine.Start(content.State.Timer, Utc);
            edits.MarkState();
            Run(500);
            Revision started = edits.Index.Find("timer").Rev;
            sync.Stop();
            sent.Clear();

            Create(edits.Index, StoredIndex.Read);      // also after a restart
            sync.Start(Send, Offset + 60000, Utc + now);
            Assert.AreEqual(started.T + 1, sent.OfType<ManifestMessage>().Single().Docs["timer"].T);
        }

        [Test]
        public void AMovedClockLeavesAnIdleTimerAlone()
        {
            GoLive();
            Revision before = edits.Index.Find("timer").Rev;
            sync.SetOffset(Offset + 60000);
            Run(100);
            Assert.IsEmpty(sent);
            Assert.AreEqual(before, edits.Index.Find("timer").Rev);
        }
    }
}
