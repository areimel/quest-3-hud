using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class SaveBatchTests
    {
        [Test]
        public void SavesOnceThenDoesWhatFollows()
        {
            var batch = new SaveBatch();
            var done = new List<string>();
            batch.Add(() => done.Add("undo a"), () => done.Add("a"));
            batch.Add(() => done.Add("undo b"), null);
            batch.Add(() => done.Add("undo c"), () => done.Add("c"));
            int saves = 0;

            Assert.IsTrue(batch.Commit(() => { saves++; return true; }));

            Assert.AreEqual(1, saves);
            CollectionAssert.AreEqual(new[] { "a", "c" }, done);
            Assert.AreEqual(0, batch.Count);
        }

        [Test]
        public void AnEmptyBatchIsNotSaved()
        {
            Assert.IsTrue(new SaveBatch().Commit(() => false));
        }

        [Test]
        public void AFailedSaveTakesMergesBackNewestFirst()
        {
            var catalog = new ScanCatalog();
            for (int i = ScanCatalog.MaxEntries; i >= 1; i--)
                catalog.Entries.Add(new ScanEntry { Id = "s" + i, SavedUtcMs = i });
            var before = catalog.Entries.ConvertAll(e => e.Id);
            var batch = new SaveBatch();
            // The second pushes out the oldest but one, after the first has pushed out the oldest.
            foreach (string id in new[] { "x", "y" })
                batch.Add(ScanCatalogStore.Merge(catalog, new ScanEntry { Id = id, SavedUtcMs = 100000 }).Undo,
                    () => Assert.Fail("Nothing follows a failed save."));

            Assert.IsFalse(batch.Commit(() => false));

            CollectionAssert.AreEqual(before, catalog.Entries.ConvertAll(e => e.Id));
        }
    }
}
