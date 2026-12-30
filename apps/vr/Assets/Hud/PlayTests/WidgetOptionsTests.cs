using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// Changes the resources widget's options from edit mode, in the sections with the least and the
    /// most awkward room, and saves a picture of each to Logs/shots.
    /// </summary>
    public sealed class WidgetOptionsTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 0.6f;
        /// <summary>Rounding allowed when checking that a button is inside its overlay.</summary>
        const float Slack = 0.5f;
        /// <summary>More than there can be pages of values.</summary>
        const int MostPages = 8;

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
        public IEnumerator OptionsChangeInASideSection() { return ChangeOptions(SectionId.Right); }

        [UnityTest]
        public IEnumerator OptionsChangeInABottomCorner() { return ChangeOptions(SectionId.BottomLeft); }

        [UnityTest]
        public IEnumerator OptionsChangeInAStrip() { return ChangeOptions(SectionId.TopCenter); }

        static IEnumerator ChangeOptions(SectionId section)
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app);
            app.SwitchProfile("workbench");
            Assert.IsTrue(app.ResetActiveProfile());
            yield return null;

            try
            {
                var group = OnlyResources(app, section);
                var skin = Option("skin");
                var show = Option("show");

                app.Edit.Enter();
                app.Edit.Select(group.Id);
                yield return null;
                AssertInside(app, section);
                Press(app, section, "Options");
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Assert.IsTrue(app.Edit.IsChoosingOptions);
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/options-" + section + ".png");
                yield return CheckEveryPage(app, section);

                // A skin, then back to the default, which is not stored.
                ShowValue(app, section, skin.Labels[1]);
                Press(app, section, skin.Labels[1]);
                yield return null;
                Assert.AreEqual(skin.Values[1], group.Widgets[0].Option("skin", null));
                Assert.IsTrue(app.Edit.IsChoosingOptions, "The options should stay open after a change.");
                Assert.AreSame(group, app.Edit.Selected);
                ShowValue(app, section, skin.Labels[0]);
                Press(app, section, skin.Labels[0]);
                yield return null;
                Assert.IsFalse(group.Widgets[0].Options.ContainsKey("skin"));

                // Switch one reading off.
                ShowValue(app, section, show.Labels[0]);
                yield return null;
                HudSmokeTests.Capture(app, ShotFolder + "/options-" + section + "-readings.png");
                Press(app, section, show.Labels[0]);
                yield return null;
                var rest = new List<string>(show.Values);
                rest.RemoveAt(0);
                Assert.AreEqual(string.Join(",", rest), group.Widgets[0].Option("show", null));
                Assert.IsTrue(app.Edit.IsChoosingOptions);
                AssertInside(app, section);

                // And all but the last, which cannot be removed.
                for (int i = 1; i < show.Values.Count - 1; i++)
                    Assert.IsTrue(app.Edit.SetOption(0, "show", show.Values[i]).Ok);
                string last = show.Values[show.Values.Count - 1];
                Assert.AreEqual(last, group.Widgets[0].Option("show", null));
                Assert.IsTrue(app.Edit.SetOption(0, "show", last).Ok);
                Assert.AreEqual(last, group.Widgets[0].Option("show", null), "The last reading should stay.");
                Assert.IsTrue(app.Edit.IsChoosingOptions);
                yield return null;
                yield return CheckEveryPage(app, section);

                Press(app, section, "Back");
                yield return null;
                Assert.IsFalse(app.Edit.IsChoosingOptions);
                Assert.AreSame(group, app.Edit.Selected);
                Assert.IsNotNull(Find(app, section, "Options"), "The group's actions should be back.");
            }
            finally
            {
                app.Edit.Exit();
                app.ResetActiveProfile();
            }
        }

        /// <summary>Empties the section and puts a resources widget there.</summary>
        static WidgetGroup OnlyResources(HudApp app, SectionId section)
        {
            foreach (var old in new List<WidgetGroup>(app.Active.GroupsIn(section)))
                Assert.IsTrue(ProfileEditor.RemoveGroup(app.Active, old.Id).Ok);
            var added = ProfileEditor.AddWidget(app.Active, section, "resources", WidgetRegistry.Fit);
            Assert.IsTrue(added.Ok, added.Reason);
            app.SaveActiveProfile();
            app.Rebuild();
            return new List<WidgetGroup>(app.Active.GroupsIn(section))[0];
        }

        static WidgetOption Option(string key)
        {
            foreach (var option in WidgetRegistry.Find("resources").Options)
                if (option.Key == key) return option;
            Assert.Fail("The resources widget has no '" + key + "' option.");
            return null;
        }

        /// <summary>Looks at every page of every option, ending on the option it started from.</summary>
        static IEnumerator CheckEveryPage(HudApp app, SectionId section)
        {
            int options = WidgetRegistry.Find("resources").Options.Count;
            for (int o = 0; o < options; o++)
            {
                for (int p = 0; p < MostPages; p++)
                {
                    yield return null;
                    AssertInside(app, section);
                    var more = Find(app, section, "More");
                    if (more == null) break;
                    more.onClick.Invoke();
                }
                NextOption(app, section);
            }
        }

        /// <summary>Turns to the option and page holding a value's button.</summary>
        static void ShowValue(HudApp app, SectionId section, string label)
        {
            int options = WidgetRegistry.Find("resources").Options.Count;
            for (int o = 0; o < options; o++)
            {
                for (int p = 0; p < MostPages; p++)
                {
                    if (Find(app, section, label) != null) return;
                    var more = Find(app, section, "More");
                    if (more == null) break;
                    more.onClick.Invoke();
                }
                NextOption(app, section);
            }
            Assert.Fail("No button '" + label + "' in " + section + ".");
        }

        static void NextOption(HudApp app, SectionId section)
        {
            foreach (var button in Buttons(app, section))
            {
                if (!button.name.EndsWith(" >")) continue;
                button.onClick.Invoke();
                return;
            }
            Assert.Fail("No way to the next option in " + section + ".");
        }

        static Button[] Buttons(HudApp app, SectionId section)
        {
            return app.Edit.Overlay(section).GetComponentsInChildren<Button>();
        }

        static Button Find(HudApp app, SectionId section, string label)
        {
            foreach (var button in Buttons(app, section))
                if (button.name == "Button " + label) return button;
            return null;
        }

        static void Press(HudApp app, SectionId section, string label)
        {
            var button = Find(app, section, label);
            Assert.IsNotNull(button, "No button '" + label + "' in " + section + ".");
            button.onClick.Invoke();
        }

        static void AssertInside(HudApp app, SectionId section)
        {
            var canvas = app.Edit.Overlay(section);
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvas.Find("Content/Column") as RectTransform);
            var area = canvas.rect;
            var corners = new Vector3[4];
            foreach (var button in Buttons(app, section))
            {
                ((RectTransform)button.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var at = canvas.InverseTransformPoint(corner);
                    Assert.IsTrue(at.x >= area.xMin - Slack && at.x <= area.xMax + Slack
                        && at.y >= area.yMin - Slack && at.y <= area.yMax + Slack,
                        button.name + " reaches outside " + section + ": " + at + " in " + area);
                }
            }
        }
    }
}
