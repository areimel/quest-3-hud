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
    /// Every skin of the resource monitor in every form and theme: nothing may leave the widget or lie
    /// on top of another label. The profile is changed in memory only and reset afterwards.
    /// </summary>
    public sealed class ResourcesWidgetTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.6f;
        /// <summary>Long enough for the five second average of a load to pass its limit.</summary>
        const float AverageSeconds = 6.5f;
        /// <summary>Long enough for a new sample to be taken and drawn.</summary>
        const float SampleSeconds = 1.5f;
        const float Tolerance = WidgetLayoutCheck.Tolerance;
        /// <summary>Of the seven readings: how many a side section shows, and how many have a gauge.</summary>
        const int LeastInASide = 6, GaugedReadings = 5;

        static readonly SectionId[] Forms = { SectionId.Right, SectionId.BottomRight, SectionId.TopCenter };

        /// <summary>High CPU, memory and temperature; nothing from the GPU, storage or download.</summary>
        sealed class TroubledSource : IResourceSource
        {
            const long Gigabyte = 1L << 30;

            public ResourceSample Read(long utcMs)
            {
                return new ResourceSample
                {
                    CpuPercent = 97f,
                    RamTotalBytes = 8 * Gigabyte,
                    RamUsedBytes = 15 * Gigabyte / 2,
                    BatteryCelsius = 47f,
                    SentBytes = utcMs * 1200
                };
            }

            public void Dispose() { }
        }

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
        public IEnumerator EverySkinFitsEveryForm()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            try
            {
                foreach (string skin in ResourceSkins.Names)
                    foreach (var section in Forms)
                    {
                        var widget = Show(app, section, skin, "");
                        yield return new WaitForSecondsRealtime(SettleSeconds);
                        CheckLayout(widget, skin + " in " + section);
                        Shot(app, skin, section.ToString());
                    }
            }
            finally { Restore(app, theme); }
        }

        [UnityTest]
        public IEnumerator EverySkinFitsEveryTheme()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            try
            {
                foreach (string themeId in app.Themes.Ids)
                    foreach (string skin in ResourceSkins.Names)
                    {
                        app.Active.ThemeId = themeId;
                        foreach (var section in Forms)
                        {
                            var widget = Show(app, section, skin, "");
                            yield return null;
                            CheckLayout(widget, skin + " in " + section + ", " + themeId);
                        }
                        // Network first, which needs the widest columns.
                        var rates = Show(app, SectionId.BottomRight, skin, "download,upload,temperature,storage");
                        yield return null;
                        CheckLayout(rates, skin + " with rates first, " + themeId);

                        var side = Show(app, SectionId.Right, skin, "");
                        yield return new WaitForSecondsRealtime(SettleSeconds);
                        Assert.GreaterOrEqual(ReadingOrder(side).Count, LeastInASide, skin + " wastes a side section, " + themeId);
                        Assert.GreaterOrEqual(side.GetComponentsInChildren<HudTrace>().Length
                            + CountNamed(side, "Dial") + CountNamed(side, "Bar"), GaugedReadings, skin + " lacks graphics, " + themeId);
                        Shot(app, skin, themeId);
                    }
            }
            finally { Restore(app, theme); }
        }

        [UnityTest]
        public IEnumerator HighAndUnknownReadingsAreMarked()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            var service = app.Services.Get<ResourceService>();
            try
            {
                service.UseSource(new TroubledSource());
                yield return new WaitForSecondsRealtime(AverageSeconds);
                foreach (string skin in ResourceSkins.Names)
                {
                    var widget = Show(app, SectionId.Right, skin, "");
                    yield return new WaitForSecondsRealtime(SettleSeconds);
                    CheckLayout(widget, skin + " with alerts");
                    foreach (string id in new[] { ResourceCatalog.Cpu, ResourceCatalog.Ram, ResourceCatalog.Temperature })
                        Assert.IsNotNull(Find(widget, "Mark " + id), skin + " should mark high " + id);
                    Assert.IsNull(Find(widget, "Mark " + ResourceCatalog.Gpu), skin);
                    Assert.AreEqual(ResourceFormat.Unknown, Find(widget, "Value " + ResourceCatalog.Gpu).text, skin);
                    Shot(app, skin, "alert");
                }
            }
            finally
            {
                service.UseSource(ResourceSources.Create());
                Restore(app, theme);
            }
        }

        [UnityTest]
        public IEnumerator AWidgetThatStaysFollowsTheFeed()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            var service = app.Services.Get<ResourceService>();
            try
            {
                foreach (string skin in ResourceSkins.Names)
                {
                    service.UseSource(ResourceSources.Create());
                    yield return new WaitForSecondsRealtime(SampleSeconds);
                    var widget = Show(app, SectionId.Right, skin, "");
                    Assert.IsNull(Find(widget, "Mark " + ResourceCatalog.Ram), skin);
                    service.UseSource(new TroubledSource());
                    yield return new WaitForSecondsRealtime(SampleSeconds);
                    Assert.AreEqual("97%", Find(widget, "Value " + ResourceCatalog.Cpu).text, skin);
                    Assert.IsNotNull(Find(widget, "Mark " + ResourceCatalog.Ram), skin);
                }
            }
            finally
            {
                service.UseSource(ResourceSources.Create());
                Restore(app, theme);
            }
        }

        [UnityTest]
        public IEnumerator TheChosenReadingsShowInOrder()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            try
            {
                foreach (string skin in ResourceSkins.Names)
                    foreach (var section in Forms)
                    {
                        var widget = Show(app, section, skin, "temperature,ram,cpu");
                        yield return null;
                        CollectionAssert.AreEqual(new[] { "Label temperature", "Label ram", "Label cpu" },
                            ReadingOrder(widget), skin + " in " + section);
                    }
            }
            finally { Restore(app, theme); }
        }

        [UnityTest]
        public IEnumerator AnUnknownSkinDrawsBars()
        {
            var app = Prepare();
            string theme = app.Active.ThemeId;
            try
            {
                Assert.IsInstanceOf<BarsSkin>(ResourceSkins.Create("hologram"));
                Assert.IsInstanceOf<DialsSkin>(ResourceSkins.Create("dIALS"));

                var widget = Show(app, SectionId.Right, "hologram", "");
                yield return null;
                Assert.IsNotNull(widget.Find("Content/Bar"), "Bars have gauges.");
                Assert.IsNull(widget.Find("Content/Dial"));
                Assert.IsNull(widget.Find("Content/Trace"));
            }
            finally { Restore(app, theme); }
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            app.SwitchProfile("workbench");
            Directory.CreateDirectory(ShotFolder);
            return app;
        }

        static void Restore(HudApp app, string theme)
        {
            app.ResetActiveProfile();
            if (app.Active.ThemeId != theme) app.SetTheme(theme);
        }

        /// <summary>Leaves one resource monitor on the visor and returns its widget.</summary>
        static Transform Show(HudApp app, SectionId section, string skin, string show)
        {
            var placement = new WidgetPlacement { Widget = "resources" };
            placement.Options[ResourcesWidget.SkinKey] = skin;
            placement.Options[ResourcesWidget.ShowKey] = show;
            var group = new WidgetGroup { Id = "g-test", Section = section.ToString() };
            group.Widgets.Add(placement);
            app.Active.Groups = new List<WidgetGroup> { group };
            app.Rebuild();
            Assert.AreEqual(1, app.Rig.Section(section).childCount, "No resource monitor in " + section);
            return app.Rig.Section(section).GetChild(0);
        }

        static void Shot(HudApp app, string skin, string what)
        {
            HudSmokeTests.Capture(app, ShotFolder + "/resources-" + skin.ToLowerInvariant() + "-" + what + ".png");
        }

        static int CountNamed(Transform widget, string name)
        {
            int count = 0;
            foreach (Transform child in widget.Find("Content")) if (child.name == name) count++;
            return count;
        }

        static TMP_Text Find(Transform widget, string name)
        {
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.name == name) return label;
            return null;
        }

        static void CheckLayout(Transform widget, string what)
        {
            WidgetLayoutCheck.Check(widget, what);
            int readings = 0;
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.name.StartsWith("Value ")) readings++;
            Assert.GreaterOrEqual(readings, 1, what + ": no reading shows.");
        }

        /// <summary>The reading labels as they are read: top to bottom, then left to right.</summary>
        static List<string> ReadingOrder(Transform widget)
        {
            var labels = new List<TMP_Text>();
            foreach (var label in widget.GetComponentsInChildren<TMP_Text>())
                if (label.name.StartsWith("Label ")) labels.Add(label);
            labels.Sort((a, b) =>
            {
                Vector2 first = WidgetLayoutCheck.In(widget, a.rectTransform).center,
                    second = WidgetLayoutCheck.In(widget, b.rectTransform).center;
                if (Mathf.Abs(first.y - second.y) > Tolerance) return second.y.CompareTo(first.y);
                return first.x.CompareTo(second.x);
            });
            return labels.ConvertAll(label => label.name);
        }
    }
}
