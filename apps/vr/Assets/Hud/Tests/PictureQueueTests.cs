using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Retries, pauses and limits of the picture queue.</summary>
    public class PictureQueueTests
    {
        private PictureQueue queue;
        private string id;
        private bool upload;

        [SetUp]
        public void SetUp()
        {
            queue = new PictureQueue();
        }

        [Test]
        public void AFailureKeepsTheRestOfTheQueue()
        {
            queue.Download("d1", new ScanPictureInfo());
            queue.Upload(new[] { "u1", "u2" });
            Take(0, "d1");
            queue.Retry("d1", 0);

            var later = PictureQueue.FirstRetryDelayMs;
            Take(later, "d1");
            Take(later, "u1");
            Take(later, "u2");
            Assert.IsFalse(queue.TryNext(later, out id, out upload));
        }

        [Test]
        public void ThePauseGrowsAndASuccessEndsIt()
        {
            var first = PictureQueue.FirstRetryDelayMs;
            queue.Upload(new[] { "u1", "u2" });
            Take(1000, "u1");
            queue.RetryUpload("u1", 1000);
            Assert.IsFalse(queue.TryNext(1000 + first - 1, out id, out upload));

            Take(1000 + first, "u2");
            queue.RetryUpload("u2", 1000 + first);
            Assert.IsFalse(queue.TryNext(1000 + 3 * first - 1, out id, out upload));

            Take(1000 + 3 * first, "u1");
            queue.Sent("u1");
            Take(1000 + 3 * first, "u2");
        }

        [Test]
        public void AClockThatGoesBackDoesNotStretchThePause()
        {
            queue.Upload(new[] { "u1" });
            Take(100000, "u1");
            queue.RetryUpload("u1", 100000);
            Take(50000, "u1");
        }

        [Test]
        public void AnUploadThatKeepsFailingIsDroppedUntilTheNextLink()
        {
            queue.Upload(new[] { "u1" });
            long now = 0;
            for (int i = 0; i < PictureQueue.MaxAttemptsPerLink; i++)
            {
                Take(now, "u1");
                queue.RetryUpload("u1", now);
                now += PictureQueue.MaxRetryDelayMs;
            }
            queue.Upload(new[] { "u1" });
            Assert.IsFalse(queue.TryNext(now, out id, out upload));

            queue.LinkUp();
            queue.Upload(new[] { "u1" });
            Take(0, "u1");
        }

        [Test]
        public void UnknownAndUnsafeIdsAreNotQueued()
        {
            queue.IsKnown = wanted => wanted != "unknown";
            queue.Upload(new[] { "unknown", "../x", "u1" });
            Take(0, "u1");
            Assert.IsFalse(queue.TryNext(out id, out upload));
        }

        [Test]
        public void NoMoreUploadsWaitThanTheCatalogHolds()
        {
            var ids = new string[ScanCatalog.MaxEntries + 5];
            for (int i = 0; i < ids.Length; i++) ids[i] = "s" + i;
            queue.Upload(ids);
            queue.Upload(new[] { "another" });

            for (int i = 0; i < ScanCatalog.MaxEntries; i++) Take(0, "s" + i);
            Assert.IsFalse(queue.TryNext(out id, out upload));
        }

        private void Take(long nowMs, string expected)
        {
            Assert.IsTrue(queue.TryNext(nowMs, out id, out upload), expected);
            Assert.AreEqual(expected, id);
        }
    }
}
