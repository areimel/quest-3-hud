using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>The power-up entrance: every motion ends exactly where a HUD without one would be.</summary>
    public sealed class EntranceTests
    {
        /// <summary>Longer than the slowest theme's entrance.</summary>
        const float SettleSeconds = 1.6f;
        /// <summary>What TextMeshPro starts a label at; anything from here up shows every character.</summary>
        const int AllVisible = 99999;

        HudApp app;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
            app = HudApp.Instance;
            // The resources here bring bars, dials and traces.
            app.SwitchProfile("workbench");
            app.Rebuild();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        [Test]
        public void EveryMotionAnimatesAndFinishesAtRest()
        {
            var homes = Homes();
            var start = DateTimeOffset.Now;
            foreach (EnterMotion kind in Enum.GetValues(typeof(EnterMotion)))
            {
                var theme = new ThemeTokens { Enter = kind, EnterSeconds = 1f, EnterStaggerSeconds = 0.1f };
                var motion = new EntranceMotion();
                motion.Begin(theme, Targets(), new HudTime(start));
                // The frame is in, and the first section is 0.3 of the way.
                motion.Tick(new HudTime(start.AddSeconds(1.3)));
                Assert.IsTrue(motion.Running, kind.ToString());
                AssertMidway(kind, homes);

                motion.Finish();
                Assert.IsFalse(motion.Running, kind.ToString());
                AssertAtRest(homes, kind.ToString());
                motion.Finish();
                AssertAtRest(homes, kind + ", finished twice");
            }
        }

        [Test]
        public void TooLongOrBackwardsInTimeFinishesAtOnce()
        {
            var homes = Homes();
            var start = DateTimeOffset.Now;
            foreach (double seconds in new[] { -5.0, 3600.0 })
            {
                var theme = new ThemeTokens { Enter = EnterMotion.Sequence };
                var motion = new EntranceMotion();
                motion.Begin(theme, Targets(), new HudTime(start));
                motion.Tick(new HudTime(start.AddSeconds(seconds)));
                Assert.IsFalse(motion.Running);
                AssertAtRest(homes, "after " + seconds + " s");
            }
        }

        [UnityTest]
        public IEnumerator EveryThemeSurvivesARebuildMidEntranceAndSettles()
        {
            string original = app.Active.ThemeId;
            try
            {
                foreach (string themeId in app.Themes.Ids)
                {
                    app.SetTheme(themeId);
                    yield return null;
                    app.Rebuild(true);
                    yield return null;
                    app.SwitchProfile("workbench");
                    yield return new WaitForSecondsRealtime(SettleSeconds);
                    AssertAtRest(Homes(), themeId);

                    // Edit mode's dimming cuts an entrance short.
                    var homes = Homes();
                    app.Rebuild(true);
                    yield return null;
                    app.SetWidgetsDimmed(true);
                    app.SetWidgetsDimmed(false);
                    AssertAtRest(homes, themeId + ", cut short");
                }
            }
            finally
            {
                app.SetTheme(original);
            }
        }

        [UnityTest]
        public IEnumerator NothingAnimatesWithEffectsOff()
        {
            bool enabled = app.State.EffectsEnabled;
            try
            {
                app.State.EffectsEnabled = false;
                var homes = Homes();
                app.Rebuild(true);
                // The old widgets are still there until the frame ends.
                yield return null;
                AssertAtRest(homes, "effects off");
            }
            finally
            {
                app.State.EffectsEnabled = enabled;
                app.Rebuild();
            }
        }

        // ---- Reading the HUD -------------------------------------------------------------

        List<EntranceTarget> Targets()
        {
            var targets = new List<EntranceTarget>
            {
                new EntranceTarget(app.Rig.Frame.GetComponent<CanvasGroup>())
            };
            foreach (var spec in SectionLayout.All)
            {
                var section = app.Rig.Section(spec.Id);
                if (spec.OverlayOnly || section.childCount == 0) continue;
                var roots = new List<RectTransform>();
                foreach (Transform child in section) roots.Add((RectTransform)child);
                targets.Add(new EntranceTarget(section.GetComponent<CanvasGroup>(), roots));
            }
            return targets;
        }

        /// <summary>Where every widget rests, by section and name, which a rebuild keeps.</summary>
        Dictionary<string, Vector2> Homes()
        {
            var homes = new Dictionary<string, Vector2>();
            foreach (var spec in SectionLayout.All)
                foreach (Transform child in app.Rig.Section(spec.Id))
                    homes[spec.Id + "/" + child.name] = ((RectTransform)child).anchoredPosition;
            return homes;
        }

        /// <summary>The setter is all an entrance needs, so the value is read from the field.</summary>
        static float RevealOf(IRevealable fill)
        {
            var field = fill.GetType().GetField("reveal", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, fill.GetType().Name + " has no reveal field.");
            return (float)field.GetValue(fill);
        }

        void AssertMidway(EnterMotion kind, Dictionary<string, Vector2> homes)
        {
            var first = Targets()[1];
            var section = first.Group.transform;
            Assert.Less(first.Group.alpha, 1f, kind.ToString());

            var fills = section.GetComponentsInChildren<IRevealable>(true);
            if (kind == EnterMotion.Sequence)
                foreach (var fill in fills) Assert.Less(RevealOf(fill), 1f);

            bool hidden = false;
            foreach (var label in section.GetComponentsInChildren<TMP_Text>(true))
                hidden |= label.maxVisibleCharacters < label.text.Length;
            Assert.AreEqual(kind == EnterMotion.TypeOn, hidden, kind + ": characters held back");

            var root = first.Roots[0];
            bool shifted = root.anchoredPosition != homes[SectionOf(section) + "/" + root.name];
            Assert.AreEqual(kind == EnterMotion.Glitch, shifted, kind + ": widgets shifted");
        }

        SectionId SectionOf(Transform section)
        {
            foreach (var spec in SectionLayout.All)
                if (app.Rig.Section(spec.Id) == section) return spec.Id;
            Assert.Fail("Not a section: " + section.name);
            return SectionId.Centre;
        }

        void AssertAtRest(Dictionary<string, Vector2> homes, string when)
        {
            Assert.AreEqual(1f, app.Rig.Frame.GetComponent<CanvasGroup>().alpha, when + ": frame");
            int fills = 0;
            foreach (var spec in SectionLayout.All)
            {
                var section = app.Rig.Section(spec.Id);
                Assert.AreEqual(1f, section.GetComponent<CanvasGroup>().alpha, when + ": " + spec.Id);
                foreach (var label in section.GetComponentsInChildren<TMP_Text>(true))
                    Assert.GreaterOrEqual(label.maxVisibleCharacters, AllVisible, when + ": " + label.name);
                foreach (var fill in section.GetComponentsInChildren<IRevealable>(true))
                {
                    Assert.AreEqual(1f, RevealOf(fill), when + ": a fill in " + spec.Id);
                    fills++;
                }
                foreach (Transform child in section)
                {
                    var home = homes[spec.Id + "/" + child.name];
                    Assert.AreEqual(home, ((RectTransform)child).anchoredPosition, when + ": " + child.name);
                }
            }
            Assert.Greater(fills, 0, "The profile should show bars, dials or traces.");
        }
    }
}
