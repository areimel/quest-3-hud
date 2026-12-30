using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// The scan catalog, its settings page and the describer's off state, in the real scene. The
    /// catalog folder is the developer's own, so each test deletes only the entries it saved.
    /// </summary>
    public sealed class CatalogTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.5f;
        const int Saves = 3;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest]
        public IEnumerator CatalogListsOpensAndDeletes()
        {
            var app = Prepare();
            var catalog = app.Services.Get<CatalogService>();
            // Saving into a full catalog would push out the developer's oldest scans.
            Assume.That(catalog.Entries.Count, Is.LessThanOrEqualTo(ScanCatalog.MaxEntries - Saves));

            var ids = new List<string>();
            var panel = new CatalogPanel(app);
            bool closed = false;
            try
            {
                SaveOne(catalog, ids, new ScanResult { Label = "book", Confidence = 0.62f }, Color.red);
                SaveOne(catalog, ids, new ScanResult
                {
                    Label = "bottle",
                    Confidence = 0.81f,
                    DistanceMetres = 1.4f,
                    Status = DescribeStatus.Done,
                    Description = new ScanDescription { Name = "Water bottle", Category = "Kitchen" }
                }, Color.green);
                SaveOne(catalog, ids, LongResult(), Color.blue);
                string newest = ids[ids.Count - 1];

                panel.Show(() => closed = true);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Shot(app, "catalog");

                app.Rebuild();
                panel.Redraw();
                Assert.AreEqual(1, app.Rig.ToolPanel.childCount, "The catalog should be drawn once.");

                Press(app.Rig.ToolPanel, "Entry " + newest);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Shot(app, "catalog-entry");

                Assert.AreEqual(1, TextPage(app), "An entry should open on its first page of text.");
                Press(app.Rig.ToolPanel, "Button >");
                yield return null;
                Assert.AreEqual(2, TextPage(app), "The pager should turn to the second page.");

                Press(app.Rig.ToolPanel, "Button Delete");
                Assert.IsNotNull(catalog.Find(newest), "One press should only arm the delete.");
                yield return null;
                Press(app.Rig.ToolPanel, "Button Sure?");
                Assert.IsNull(catalog.Find(newest));
                yield return null;

                Press(app.Rig.ToolPanel, "Button Close");
                Assert.IsTrue(closed, "Close should call back.");
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);

                closed = false;
                panel.Show(() => closed = true);
                panel.Hide();
                Assert.IsFalse(closed, "Hide should not call back.");
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
            }
            finally
            {
                panel.Hide();
                foreach (string id in ids) catalog.Delete(id);
            }
        }

        [Test]
        public void ALateDescriptionReachesTheSavedEntry()
        {
            var app = Prepare();
            var catalog = app.Services.Get<CatalogService>();
            Assume.That(catalog.Entries.Count, Is.LessThan(ScanCatalog.MaxEntries));

            string id = null;
            try
            {
                var result = new ScanResult { Label = "cup", Confidence = 0.9f, Status = DescribeStatus.Pending };
                Assert.IsTrue(catalog.Save(result, null));
                id = catalog.Entries[0].Id;

                result.Description = new ScanDescription { Name = "Mug" };
                result.Status = DescribeStatus.Done;
                catalog.DescriptionArrived(result);

                Assert.AreEqual("Mug", catalog.Find(id).Title);
            }
            finally
            {
                if (id != null) catalog.Delete(id);
            }
        }

        [UnityTest]
        public IEnumerator ARemoteEditShowsOnTheOpenEntry()
        {
            var app = Prepare();
            var catalog = app.Services.Get<CatalogService>();
            Assume.That(catalog.Entries.Count, Is.LessThan(ScanCatalog.MaxEntries));

            var ids = new List<string>();
            var changes = new List<string>();
            System.Action<string, bool, bool> record = (id, deleted, remote) =>
                changes.Add(id + " " + deleted + " " + remote);
            var panel = new CatalogPanel(app);
            try
            {
                SaveOne(catalog, ids, new ScanResult
                {
                    Label = "scissors",
                    Confidence = 0.87f,
                    DistanceMetres = 0.62f,
                    Status = DescribeStatus.Done,
                    Description = new ScanDescription { Name = "Scissors", Category = "Hand tool" }
                }, Color.yellow);
                string saved = ids[0];
                var jpeg = catalog.ReadPicture(saved);
                Assert.IsNotNull(jpeg, "The saved picture should be readable.");

                panel.Show(() => { });
                Press(app.Rig.ToolPanel, "Entry " + saved);
                Press(app.Rig.ToolPanel, "Button Delete");
                catalog.EntryChanged += record;

                var edit = new ScanEntry
                {
                    Id = saved,
                    Description = new ScanDescription { Name = "Kitchen scissors", Category = "Hand tool" },
                    Notes = "Left drawer.\nNeeds sharpening.",
                    Tags = new List<string> { "tool", "bench" }
                };
                Assert.IsTrue(catalog.Apply(edit));
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Shot(app, "catalog-notes");

                Assert.IsNull(Find(app.Rig.ToolPanel, "Button Sure?"), "A change should disarm Delete.");
                Assert.IsTrue(Shows(app, "Kitchen scissors"));
                Assert.IsTrue(Shows(app, "Tags: tool, bench"));
                Assert.IsTrue(Shows(app, "Needs sharpening."));

                Assert.IsTrue(catalog.SetPicture(saved, jpeg));
                Assert.IsFalse(catalog.SetPicture(saved, new byte[] { 1, 2, 3 }));
                Assert.IsNotNull(catalog.Thumbnail(catalog.Find(saved)));

                Assert.IsTrue(catalog.RemoveRemote(saved));
                Assert.IsNull(catalog.Find(saved));
                Assert.IsNull(catalog.ReadPicture(saved));
                Assert.IsNotNull(Find(app.Rig.ToolPanel, "Button Close"), "The list should be showing again.");
                Assert.IsNull(Find(app.Rig.ToolPanel, "Button Back"));

                CollectionAssert.AreEqual(new[]
                {
                    saved + " False True", saved + " False True", saved + " True True"
                }, changes);
            }
            finally
            {
                catalog.EntryChanged -= record;
                panel.Hide();
                foreach (string id in ids) catalog.Delete(id);
            }
        }

        [UnityTest]
        public IEnumerator ScanSettingsPageShows()
        {
            var app = Prepare();
            var settings = app.State.Scan;
            bool enabled = settings.ServerEnabled;
            string url = settings.ServerUrl, model = settings.Model;
            try
            {
                settings.ServerEnabled = true;
                settings.ServerUrl = "http://192.168.1.20:8888";

                app.Edit.Enter();
                for (int i = 0; i < 2; i++)
                {
                    yield return null;
                    Press(app.Rig.transform.Find("Visor/Settings"), "Button More");
                }
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Assert.IsNotNull(Find(app.Rig.transform.Find("Visor/Settings"), "Button Test server"),
                    "The third page should be the scan server's.");
                Shot(app, "settings-scan");
            }
            finally
            {
                app.Edit.Exit();
                settings.ServerEnabled = enabled;
                settings.ServerUrl = url;
                settings.Model = model;
                app.MarkStateDirty();
            }
        }

        [Test]
        public void DescriberDoesNothingWhenNotConfigured()
        {
            var app = Prepare();
            var settings = app.State.Scan;
            bool enabled = settings.ServerEnabled;
            try
            {
                settings.ServerEnabled = false;
                var result = new ScanResult { Label = "cup" };
                bool called = false;

                app.Services.Get<DescriberService>().Describe(result, null, () => called = true);

                Assert.AreEqual(DescribeStatus.None, result.Status);
                Assert.IsFalse(called);
            }
            finally
            {
                settings.ServerEnabled = enabled;
            }
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            app.SwitchProfile("workbench");
            app.Modes.Set(VisorModeIds.Standard);
            return app;
        }

        /// <summary>Saves with a plain picture of one colour and remembers the new entry's id.</summary>
        static void SaveOne(CatalogService catalog, List<string> ids, ScanResult result, Color color)
        {
            var picture = new Texture2D(64, 64, TextureFormat.RGB24, false);
            var pixels = new Color[64 * 64];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            picture.SetPixels(pixels);
            picture.Apply();

            bool saved = catalog.Save(result, picture);
            Object.Destroy(picture);
            Assert.IsTrue(saved, "The scan should be saved.");
            ids.Add(catalog.Entries[0].Id);
            Assert.IsNotNull(catalog.Thumbnail(catalog.Entries[0]), "The saved picture should load.");
        }

        /// <summary>Every field filled to near its limit, which is more than one page of text.</summary>
        static ScanResult LongResult()
        {
            var description = new ScanDescription
            {
                Name = "Ceramic coffee mug",
                Category = "Kitchenware",
                Summary = "A glazed stoneware mug with a wide handle and a slightly tapered body. It holds "
                    + "about 350 millilitres and shows light wear around the rim, with a faint ring inside "
                    + "from regular use. The glaze is a deep blue that fades to bare clay at the base."
            };
            for (int i = 1; i <= ScanDescription.MaxDetails; i++)
                description.Details.Add("Detail " + i + ": safe for the dishwasher and microwave, and heavy "
                    + "enough not to tip over when the spoon is left standing in it.");
            return new ScanResult
            {
                Label = "cup",
                Confidence = 0.93f,
                DistanceMetres = 0.6f,
                Status = DescribeStatus.Done,
                Description = description
            };
        }

        static Button Find(Transform parent, string name)
        {
            foreach (var button in parent.GetComponentsInChildren<Button>())
                if (button.name == name) return button;
            return null;
        }

        /// <summary>Found afresh for every press, because a panel redraws after each one.</summary>
        static void Press(Transform parent, string name)
        {
            var button = Find(parent, name);
            Assert.IsNotNull(button, "There is no '" + name + "' to press.");
            button.onClick.Invoke();
        }

        static bool Shows(HudApp app, string text)
        {
            foreach (var label in app.Rig.ToolPanel.GetComponentsInChildren<TMP_Text>())
                if (label.text.Contains(text)) return true;
            return false;
        }

        static int TextPage(HudApp app)
        {
            foreach (var label in app.Rig.ToolPanel.GetComponentsInChildren<TMP_Text>())
                if (label.overflowMode == TextOverflowModes.Page) return label.pageToDisplay;
            Assert.Fail("The entry has no paged text.");
            return 0;
        }

        static void Shot(HudApp app, string name)
        {
            Directory.CreateDirectory(ShotFolder);
            HudSmokeTests.Capture(app, ShotFolder + "/" + name + ".png");
        }
    }
}
