using System.IO;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Migration, backups and crash safety of profile files on disk.</summary>
    public partial class StorageTests
    {
        private const string Version1 = "{\"id\":\"alpha\",\"slots\":{\"Right\":{\"widget\":\"timers\"}}}";

        private string WriteUserFile(string name, string text)
        {
            Directory.CreateDirectory(userDir);
            string path = Path.Combine(userDir, name);
            File.WriteAllText(path, text);
            return path;
        }

        [Test]
        public void Profiles_Version1UserFile_IsBackedUpOnce()
        {
            string path = WriteUserFile("alpha.json", Version1);
            string backup = Path.Combine(userDir, "alpha.v1.bak");
            var store = Store();
            Assert.AreEqual("timers", store.Get("alpha").FirstIn(SectionId.Right).Widget);
            Assert.IsFalse(File.Exists(backup), "Loading alone must not write anything.");

            Assert.IsTrue(store.Save(store.Get("alpha")));
            Assert.IsTrue(store.Rename("alpha", "Again"));

            Assert.AreEqual(Version1, File.ReadAllText(backup));
            StringAssert.DoesNotContain("\"slots\"", File.ReadAllText(path));
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, Store().Ids);
        }

        [Test]
        public void Profiles_UnreadableFile_IsReportedAndNeverLost()
        {
            WriteUserFile("alpha.json", "{ broken");
            var reports = new System.Collections.Generic.List<string>();

            var store = new ProfileStore(Defaults(), userDir, reports.Add);

            Assert.AreEqual(1, reports.Count);
            StringAssert.Contains("alpha.json", reports[0]);
            Assert.AreEqual(1, store.Errors.Count);
            Assert.IsTrue(store.Save(store.Get("alpha")));
            Assert.AreEqual("{ broken", File.ReadAllText(Path.Combine(userDir, "alpha.bad")));
        }

        [Test]
        public void Profiles_StrayTemporaryFile_IsRecoveredOnlyWithoutARealOne()
        {
            WriteUserFile("mine.json.tmp", "{\"id\":\"mine\",\"name\":\"Recovered\"}");
            WriteUserFile("alpha.json", "{\"id\":\"alpha\",\"name\":\"Real\"}");
            WriteUserFile("alpha.json.tmp", "{\"id\":\"alpha\",\"name\":\"Stale\"}");

            var store = Store();

            Assert.AreEqual("Recovered", store.Get("mine").Name);
            Assert.AreEqual("Real", store.Get("alpha").Name);
            Assert.IsTrue(store.Delete("mine"));
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, Store().Ids);
        }

        [Test]
        public void Json_FailedWrite_LeavesTheOldFileAndSaysSo()
        {
            var store = Store();
            Assert.IsTrue(store.Rename("alpha", "Before"));
            // A folder where the temporary file should go makes the write fail.
            Directory.CreateDirectory(Path.Combine(userDir, "alpha.json.tmp"));

            Assert.IsFalse(store.Rename("alpha", "After"));

            Assert.AreEqual("Before", Store().Get("alpha").Name);
        }

        [Test]
        public void Profiles_ShippedFiles_AreValidVersion2()
        {
            string[] files = Directory.GetFiles("Assets/Hud/Resources/hud/profiles", "*.json");
            Assert.AreEqual(3, files.Length);
            foreach (string file in files)
            {
                Profile p;
                string error;
                Assert.IsTrue(HudJson.TryReadFile(file, out p, out error), file + ": " + error);
                int groups = p.Groups.Count;
                p.Normalise();

                Assert.AreEqual(2, p.Version, file);
                Assert.IsNull(p.Slots, file);
                Assert.AreEqual(0, p.Unplaced.Count, file);
                Assert.AreEqual(groups, p.Groups.Count, file);
            }
        }

        [Test]
        public void Profiles_FromANewerApp_AreLeftAloneAndBackedUpBeforeAnOverwrite()
        {
            Directory.CreateDirectory(userDir);
            string path = Path.Combine(userDir, "alpha.json");
            string newer = "{ \"version\": 3, \"id\": \"alpha\", \"name\": \"From the future\", \"layers\": [ 1 ] }";
            File.WriteAllText(path, newer);

            var store = Store();
            Assert.AreEqual("Alpha", store.Get("alpha").Name, "The shipped profile is used instead.");
            Assert.AreEqual(1, store.Errors.Count);
            Assert.AreEqual(newer, File.ReadAllText(path));

            Assert.IsTrue(store.Save(store.Get("alpha")));
            Assert.AreEqual(newer, File.ReadAllText(Path.Combine(userDir, "alpha.v3.bak")));
        }

        [TestCase("../state")]
        [TestCase("a/b")]
        [TestCase("a.b")]
        [TestCase("")]
        public void Profiles_AnIdThatIsNotAPlainFileName_IsNeverLoadedOrSaved(string id)
        {
            Directory.CreateDirectory(userDir);
            File.WriteAllText(Path.Combine(userDir, "odd.json"), HudJson.Write(new Profile { Id = id, Name = "Odd" }));

            var store = Store();
            Assert.AreEqual(2, store.Ids.Count);
            Assert.IsFalse(store.Save(new Profile { Id = id, Name = "Odd" }));
            Assert.AreEqual(2, store.Ids.Count);
            Assert.IsFalse(File.Exists(Path.Combine(root, "state.json")));
        }

        [Test]
        public void Profiles_Duplicate_ThatCannotBeWritten_LeavesNoCopyBehind()
        {
            // A file where the folder should be makes every write fail.
            Directory.CreateDirectory(root);
            File.WriteAllText(userDir, "in the way");

            var store = Store();
            Assert.IsNull(store.Duplicate("alpha", "Copy"));
            Assert.AreEqual(2, store.Ids.Count);
        }
    }
}
