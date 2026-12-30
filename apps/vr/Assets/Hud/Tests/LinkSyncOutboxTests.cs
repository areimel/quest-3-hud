using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>What goes into one message, and how a scan's picture is told of.</summary>
    public sealed partial class LinkSyncTests
    {
        static ScanPictureInfo Announced()
        {
            return new ScanPictureInfo { Sha256 = new string('a', 64), Bytes = 12 };
        }

        ScanEntry HoldScan(string imageFile)
        {
            ScanEntry entry = Scan("s1", 5);
            entry.ImageFile = imageFile;
            content.Catalog.Entries.Add(entry);
            GoLive();
            return entry;
        }

        void Edit(ScanEntry entry, string notes)
        {
            entry.Notes = notes;
            edits.MarkScan(entry.Id);
            Run(500);
        }

        [Test]
        public void ADocumentQueuedTwiceGoesOnceInAMessage()
        {
            GoLive();
            var outgoing = new LinkOutbox(Send, _ => { });
            outgoing.AddEach(new[] { "timer" });
            outgoing.AddTogether(new System.Collections.Generic.List<string> { "timer", "prefs" });
            outgoing.Pump(edits.Index, content.Content, 0);
            CollectionAssert.AreEquivalent(new[] { "timer", "prefs" }, SentDocs().Select(d => d.Id));
            Assert.IsTrue(outgoing.Empty);
        }

        [Test]
        public void AScanStillWaitingForItsPictureSaysWhichItIs()
        {
            ScanEntry entry = HoldScan("");
            content.Lacking["s1"] = Announced();
            Edit(entry, "mine");
            Assert.AreEqual(12, (long)SentDocs().Single().Body["picture"]["bytes"]);
        }

        [Test]
        public void AScanWhosePictureCannotBeReadIsHeldBack()
        {
            ScanEntry entry = HoldScan("s1.jpg");
            Edit(entry, "mine");
            Assert.IsEmpty(SentDocs());

            content.FilePicture = Announced();
            Edit(entry, "mine again");
            Assert.AreEqual(12, (long)SentDocs().Single().Body["picture"]["bytes"]);
        }
    }
}
