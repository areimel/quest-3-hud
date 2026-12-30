using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class CatalogApplyTests
    {
        static ScanEntry Entry(string id, long savedUtcMs)
        {
            return new ScanEntry { Id = id, SavedUtcMs = savedUtcMs, Label = "cup", Confidence = 0.5f };
        }

        static ScanCatalog Catalog(params ScanEntry[] entries)
        {
            return new ScanCatalog { Entries = new List<ScanEntry>(entries) };
        }

        static List<string> Ids(ScanCatalog catalog)
        {
            return catalog.Entries.ConvertAll(e => e.Id);
        }

        static ScanCatalog Full()
        {
            var catalog = new ScanCatalog();
            for (int i = ScanCatalog.MaxEntries; i >= 1; i--) catalog.Entries.Add(Entry("s" + i, i * 10L));
            return catalog;
        }

        [Test]
        public void Merge_TakesOnlyWhatThePcMayEdit()
        {
            var own = Entry("a", 1000L);
            own.ImageFile = "a.jpg";
            var catalog = Catalog(own);
            var incoming = Entry("a", 5L);
            incoming.Label = "bottle";
            incoming.Confidence = 0.9f;
            incoming.DistanceMetres = 2f;
            incoming.ImageFile = "other.jpg";
            incoming.Description = new ScanDescription { Name = " Mug " };
            incoming.Notes = " Left drawer.\r\nChipped. ";
            incoming.Tags = new List<string> { "Tool", "tool", " Bench " };

            ScanMerge merge = ScanCatalogStore.Merge(catalog, incoming);

            Assert.IsTrue(merge.Changed);
            Assert.IsFalse(merge.Added);
            Assert.IsTrue(merge.DescriptionChanged);
            Assert.AreSame(own, merge.Entry);
            Assert.AreEqual(1000L, own.SavedUtcMs);
            Assert.AreEqual("cup", own.Label);
            Assert.AreEqual(0.5f, own.Confidence);
            Assert.AreEqual(0f, own.DistanceMetres);
            Assert.AreEqual("a.jpg", own.ImageFile);
            Assert.AreEqual("Mug", own.Description.Name);
            Assert.AreEqual("Left drawer.\nChipped.", own.Notes);
            CollectionAssert.AreEqual(new[] { "tool", "bench" }, own.Tags);
            Assert.AreEqual(" Mug ", incoming.Description.Name, "The incoming scan is left alone.");
        }

        [Test]
        public void Merge_SaysWhenOnlyNotesChanged_OrNothing()
        {
            var catalog = Catalog(Entry("a", 1000L));
            var incoming = Entry("a", 1000L);
            Assert.IsFalse(ScanCatalogStore.Merge(catalog, incoming).Changed);

            incoming.Notes = "Mine.";
            ScanMerge merge = ScanCatalogStore.Merge(catalog, incoming);
            Assert.IsTrue(merge.Changed);
            Assert.IsFalse(merge.DescriptionChanged);
        }

        [Test]
        public void Merge_Undo_PutsAnUpdateBack()
        {
            var own = Entry("a", 1000L);
            own.Notes = "Old.";
            own.Tags = new List<string> { "old" };
            var description = own.Description;
            var incoming = Entry("a", 1000L);
            incoming.Notes = "New.";
            incoming.Description = new ScanDescription { Name = "Mug" };

            ScanCatalogStore.Merge(Catalog(own), incoming).Undo();

            Assert.AreEqual("Old.", own.Notes);
            CollectionAssert.AreEqual(new[] { "old" }, own.Tags);
            Assert.AreSame(description, own.Description);
        }

        [Test]
        public void Merge_InsertsInSavedOrder_WithoutAPicture()
        {
            var catalog = Catalog(Entry("new", 3000L), Entry("old", 1000L));
            var incoming = Entry("mid", 2000L);
            incoming.ImageFile = "elsewhere.jpg";

            ScanMerge merge = ScanCatalogStore.Merge(catalog, incoming);

            Assert.IsTrue(merge.Added);
            CollectionAssert.AreEqual(new[] { "new", "mid", "old" }, Ids(catalog));
            Assert.AreEqual("", merge.Entry.ImageFile);
            Assert.IsEmpty(merge.Dropped);
            merge.Undo();
            CollectionAssert.AreEqual(new[] { "new", "old" }, Ids(catalog));
        }

        [Test]
        public void Merge_DropsTheOldestPastTheCap_AndUndoBringsItBack()
        {
            var catalog = Full();
            var before = Ids(catalog);

            ScanMerge merge = ScanCatalogStore.Merge(catalog, Entry("fresh", 100000L));

            Assert.AreEqual(ScanCatalog.MaxEntries, catalog.Entries.Count);
            Assert.AreEqual("fresh", catalog.Entries[0].Id);
            Assert.AreEqual("s1", merge.Dropped[0].Id);
            merge.Undo();
            CollectionAssert.AreEqual(before, Ids(catalog));
        }

        [Test]
        public void Merge_ReportsAScanTooOldToStay()
        {
            var catalog = Full();
            var before = Ids(catalog);

            ScanMerge merge = ScanCatalogStore.Merge(catalog, Entry("ancient", 1L));

            CollectionAssert.AreEqual(new[] { merge.Entry }, merge.Dropped);
            CollectionAssert.AreEqual(before, Ids(catalog));
            merge.Undo();
            CollectionAssert.AreEqual(before, Ids(catalog));
        }

        [Test]
        public void Merge_RefusesAnUnusableId()
        {
            var catalog = new ScanCatalog();
            Assert.IsNull(ScanCatalogStore.Merge(catalog, null));
            Assert.IsNull(ScanCatalogStore.Merge(catalog, Entry("", 1L)));
            Assert.IsNull(ScanCatalogStore.Merge(catalog, Entry("../a", 1L)));
            Assert.IsEmpty(catalog.Entries);
        }

        // The smallest bytes that declare a size: start of image, an application segment to skip, a frame header.
        private static byte[] Jpeg(int width, int height)
        {
            return new byte[]
            {
                0xFF, 0xD8,
                0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00,
                0xFF, 0xC0, 0x00, 0x0B, 0x08,
                (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width,
                0x01, 0x01, 0x11, 0x00,
                0xFF, 0xD9,
            };
        }

        [Test]
        public void IsPicture_WantsAJpegOfAllowedSize()
        {
            Assert.IsTrue(ScanCatalogStore.IsPicture(Jpeg(640, 480)));
            Assert.IsTrue(ScanCatalogStore.IsPicture(Jpeg(ScanCatalogStore.MaxPictureSide, 1)));
            Assert.IsFalse(ScanCatalogStore.IsPicture(Jpeg(ScanCatalogStore.MaxPictureSide + 1, 480)), "too wide");
            Assert.IsFalse(ScanCatalogStore.IsPicture(Jpeg(640, 60000)), "too tall");
            Assert.IsFalse(ScanCatalogStore.IsPicture(Jpeg(0, 480)), "no width");
            Assert.IsFalse(ScanCatalogStore.IsPicture(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }), "no frame header");
            Assert.IsFalse(ScanCatalogStore.IsPicture(null));
            Assert.IsFalse(ScanCatalogStore.IsPicture(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
            var large = new byte[LinkProtocol.MaxPictureBytes + 1];
            large[0] = large[2] = 0xFF;
            large[1] = 0xD8;
            Assert.IsFalse(ScanCatalogStore.IsPicture(large));
        }

        [Test]
        public void Store_ReadsBackAPicture()
        {
            string dir = Path.Combine(Path.GetTempPath(), "hud-apply-tests-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ScanCatalogStore(dir);
                var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
                var entry = new ScanEntry { Id = "a", ImageFile = store.WriteImage("a", jpeg) };

                CollectionAssert.AreEqual(jpeg, store.ReadImage(entry));
                Assert.IsNull(store.ReadImage(new ScanEntry { ImageFile = "none.jpg" }));
                Assert.IsNull(store.ReadImage(null));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
