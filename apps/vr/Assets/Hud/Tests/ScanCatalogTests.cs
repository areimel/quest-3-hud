using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ScanCatalogTests
    {
        private string root;
        private string dir;
        private List<string> warnings;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "hud-scan-tests-" + Guid.NewGuid().ToString("N"));
            dir = Path.Combine(root, "scans");
            warnings = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        private ScanCatalogStore Store() { return new ScanCatalogStore(dir, warnings.Add); }

        private static ScanResult Result(string label)
        {
            return new ScanResult { Label = label, Confidence = 0.87f, DistanceMetres = 1.4f };
        }

        [Test]
        public void Catalog_RoundTripsThroughTheStore()
        {
            var result = Result("cup");
            result.Description = new ScanDescription { Name = "Mug", Category = "Kitchen", Summary = "Holds tea." };
            result.Description.Details.Add("Ceramic");
            var catalog = new ScanCatalog();
            catalog.Add(result, "a", 1000L, "a.jpg");

            Assert.IsTrue(Store().Save(catalog));
            ScanEntry back = Store().Load().Find("a");

            Assert.AreEqual(1000L, back.SavedUtcMs);
            Assert.AreEqual("cup", back.Label);
            Assert.AreEqual(0.87f, back.Confidence);
            Assert.AreEqual(1.4f, back.DistanceMetres);
            Assert.AreEqual("a.jpg", back.ImageFile);
            Assert.AreEqual("Mug", back.Title);
            Assert.AreEqual("Kitchen", back.Description.Category);
            CollectionAssert.AreEqual(new[] { "Ceramic" }, back.Description.Details);
            StringAssert.DoesNotContain("\"title\"", File.ReadAllText(Path.Combine(dir, "catalog.json")));
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void Catalog_AddsNewestFirst_AndCopiesTheDescription()
        {
            var catalog = new ScanCatalog();
            var result = Result("cup");
            result.Description.Name = "Mug";
            catalog.Add(result, "a", 1L, null);
            result.Description.Name = "Changed";
            catalog.Add(Result("book"), "b", 2L, null);

            Assert.AreEqual("b", catalog.Entries[0].Id);
            Assert.AreEqual("Mug", catalog.Find("a").Description.Name);
            Assert.AreEqual("", catalog.Find("a").ImageFile);
        }

        [Test]
        public void Catalog_ReturnsWhatTheCapDrops()
        {
            var catalog = new ScanCatalog();
            for (int i = 0; i < ScanCatalog.MaxEntries; i++)
                Assert.IsEmpty(catalog.Add(Result("cup"), "id" + i, i, "id" + i + ".jpg"));

            var dropped = catalog.Add(Result("cup"), "new", 1000L, "new.jpg");

            Assert.AreEqual(ScanCatalog.MaxEntries, catalog.Entries.Count);
            Assert.AreEqual(1, dropped.Count);
            Assert.AreEqual("id0", dropped[0].Id);
            Assert.AreEqual("new", catalog.Entries[0].Id);
        }

        [Test]
        public void Catalog_ReplacingAnId_NeverReportsTheNewPicture()
        {
            var catalog = new ScanCatalog();
            catalog.Add(Result("cup"), "a", 1L, "a.jpg");

            Assert.IsEmpty(catalog.Add(Result("cup"), "a", 2L, "a.jpg"));
            var dropped = catalog.Add(Result("cup"), "a", 3L, "other.jpg");

            Assert.AreEqual(1, catalog.Entries.Count);
            Assert.AreEqual("a.jpg", dropped[0].ImageFile);
        }

        [Test]
        public void Catalog_RemoveReturnsTheEntry()
        {
            var catalog = new ScanCatalog();
            catalog.Add(Result("cup"), "a", 1L, "a.jpg");

            Assert.IsNull(catalog.Remove("nope"));
            Assert.IsNull(catalog.Remove(null));
            Assert.AreEqual("a.jpg", catalog.Remove("a").ImageFile);
            Assert.IsNull(catalog.Find("a"));
        }

        [Test]
        public void Catalog_Normalise_RepairsEntries()
        {
            var catalog = new ScanCatalog
            {
                Entries = new List<ScanEntry>
                {
                    new ScanEntry { Id = "old", SavedUtcMs = 1L, Description = null, Label = null },
                    null,
                    new ScanEntry { Id = "new", SavedUtcMs = 3L },
                    new ScanEntry { Id = "old", SavedUtcMs = 2L, Label = "later" },
                    new ScanEntry { Id = "" }
                }
            };

            catalog.Normalise();

            Assert.AreEqual(2, catalog.Entries.Count);
            Assert.AreEqual("new", catalog.Entries[0].Id);
            Assert.AreEqual("later", catalog.Entries[1].Label);
            Assert.IsNotNull(catalog.Entries[1].Description);

            catalog.Entries = null;
            catalog.Normalise();
            Assert.IsEmpty(catalog.Entries);
        }

        [Test]
        public void Catalog_Normalise_CleansNotesAndTags()
        {
            var entry = new ScanEntry
            {
                Id = "a",
                Notes = "  first\r\nsecond\rthird\n ",
                Tags = new List<string> { " Tool ", null, "", "tool", "A\nB", new string('t', 40) }
            };
            var many = new ScanEntry { Id = "b", Notes = new string('n', 500), Tags = new List<string>() };
            for (int i = 0; i < 12; i++) many.Tags.Add("tag" + i);
            var none = new ScanEntry { Id = "c", Notes = null, Tags = null };
            var catalog = new ScanCatalog { Entries = new List<ScanEntry> { entry, many, none } };

            catalog.Normalise();

            Assert.AreEqual("first\nsecond\nthird", entry.Notes);
            CollectionAssert.AreEqual(new[] { "tool", "a b", new string('t', ScanEntry.MaxTagLength) }, entry.Tags);
            Assert.AreEqual(ScanEntry.MaxNotesLength, many.Notes.Length);
            Assert.AreEqual(ScanEntry.MaxTags, many.Tags.Count);
            Assert.AreEqual("", none.Notes);
            Assert.IsEmpty(none.Tags);
        }

        [Test]
        public void Catalog_NotesAndTags_RoundTrip_AndOldFilesStillLoad()
        {
            var catalog = new ScanCatalog();
            catalog.Add(Result("cup"), "a", 1L, null);
            catalog.Entries[0].Notes = "one\ntwo";
            catalog.Entries[0].Tags.Add("kitchen");

            string json = HudJson.Write(catalog);
            ScanCatalog back, old;

            StringAssert.Contains("\"notes\"", json);
            StringAssert.Contains("\"tags\"", json);
            Assert.IsTrue(HudJson.TryRead(json, out back));
            Assert.AreEqual("one\ntwo", back.Find("a").Notes);
            CollectionAssert.AreEqual(new[] { "kitchen" }, back.Find("a").Tags);
            Assert.IsTrue(HudJson.TryRead("{\"version\":1,\"entries\":[{\"id\":\"a\"}]}", out old));
            old.Normalise();
            Assert.AreEqual("", old.Find("a").Notes);
            Assert.IsEmpty(old.Find("a").Tags);
        }

        [Test]
        public void Store_NoFile_GivesAnEmptyCatalogQuietly()
        {
            Assert.IsEmpty(Store().Load().Entries);
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void Store_UnreadableIndex_IsKeptAsBad()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "catalog.json"), "{ not json");
            var store = Store();

            Assert.IsEmpty(store.Load().Entries);
            Assert.IsNotEmpty(warnings);
            Assert.IsTrue(store.Save(new ScanCatalog()));
            Assert.AreEqual("{ not json", File.ReadAllText(Path.Combine(dir, "catalog.bad")));
        }

        [Test]
        public void Store_WritesAndDeletesImages()
        {
            var store = Store();

            string name = store.WriteImage("a", new byte[] { 1, 2 });
            Assert.AreEqual("a.jpg", name);
            Assert.AreEqual(name, store.WriteImage("a", new byte[] { 3 }));
            var entry = new ScanEntry { Id = "a", ImageFile = name };
            CollectionAssert.AreEqual(new byte[] { 3 }, File.ReadAllBytes(store.ImagePath(entry)));

            store.DeleteImage(entry);
            store.DeleteImage(entry);
            store.DeleteImage(null);

            Assert.IsFalse(File.Exists(Path.Combine(dir, name)));
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void Store_WriteImage_RefusesBadInput()
        {
            var store = Store();

            Assert.IsNull(store.WriteImage("../a", new byte[] { 1 }));
            Assert.IsNull(store.WriteImage(null, new byte[] { 1 }));
            Assert.IsNull(store.WriteImage("a", null));
            Assert.IsNull(store.WriteImage("a", new byte[0]));
        }

        [Test]
        public void Store_ImageFile_CannotLeaveTheFolder()
        {
            var store = Store();
            store.Save(new ScanCatalog());
            string outside = Path.Combine(root, "keep.jpg");
            File.WriteAllText(outside, "x");

            store.DeleteImage(new ScanEntry { ImageFile = "../keep.jpg" });
            store.DeleteImage(new ScanEntry { ImageFile = outside });
            store.DeleteImage(new ScanEntry { ImageFile = ".." });
            store.DeleteImage(new ScanEntry { ImageFile = "catalog.json" });

            Assert.IsTrue(File.Exists(outside));
            Assert.IsTrue(File.Exists(Path.Combine(dir, "catalog.json")));
            Assert.AreEqual(Path.Combine(dir, "keep.jpg"), store.ImagePath(new ScanEntry { ImageFile = outside }));
            Assert.IsNull(store.ImagePath(new ScanEntry()));
        }
    }
}
