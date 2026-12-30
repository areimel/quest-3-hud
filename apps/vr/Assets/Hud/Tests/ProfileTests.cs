using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    internal static class ProfileTestExtensions
    {
        /// <summary>The first widget in a section, or null when it is empty.</summary>
        public static WidgetPlacement FirstIn(this Profile profile, SectionId section)
        {
            foreach (var group in profile.GroupsIn(section))
                foreach (var widget in group.Widgets) return widget;
            return null;
        }

        /// <summary>Adds a one-widget group without any fit checks.</summary>
        public static WidgetPlacement Put(this Profile profile, SectionId section, string widgetId)
        {
            var widget = new WidgetPlacement { Widget = widgetId };
            var group = new WidgetGroup { Id = "g-" + section, Section = section.ToString() };
            group.Widgets.Add(widget);
            profile.Groups.Add(group);
            return widget;
        }
    }

    public class ProfileTests
    {
        private static Profile With(params object[] sectionThenWidget)
        {
            var p = new Profile { Id = "p", Name = "P" };
            for (int i = 0; i < sectionThenWidget.Length; i += 2)
                p.Groups.Add(Group(sectionThenWidget[i].ToString(), (string)sectionThenWidget[i + 1]));
            return p;
        }

        private static WidgetGroup Group(string section, params string[] widgets)
        {
            var group = new WidgetGroup { Section = section };
            foreach (string w in widgets) group.Widgets.Add(new WidgetPlacement { Widget = w });
            return group;
        }

        private static Profile Read(string json)
        {
            Profile p;
            Assert.IsTrue(HudJson.TryRead(json, out p));
            p.Normalise();
            return p;
        }

        private const string Version1 = "{\"id\":\"p\",\"follow\":{\"mode\":\"Lazy\"},\"slots\":{"
            + "\"TopLeft\":{\"widget\":\"clock\"},"
            + "\"Left\":{\"widget\":\"notes\",\"options\":{\"list\":\"Bench\"}},"
            + "\"Middle\":{\"widget\":\"battery\"},"
            + "\"Right\":{\"widget\":\"hologram\"}}}";

        [Test]
        public void Version1_MigratesToOneGroupPerSlot()
        {
            var p = Read(Version1);

            Assert.AreEqual(2, p.Version);
            Assert.IsNull(p.Slots);
            CollectionAssert.AreEqual(new[] { "g-topleft", "g-left", "g-right" }, p.Groups.ConvertAll(g => g.Id));
            CollectionAssert.AreEqual(new[] { "TopLeft", "Left", "Right" }, p.Groups.ConvertAll(g => g.Section));
            Assert.AreEqual("Bench", p.FirstIn(SectionId.Left).Option("list", "x"));
            Assert.AreEqual(FollowMode.Lazy, p.Follow.Mode);
        }

        [Test]
        public void Version1_KeepsUnknownSlotsAndWidgets()
        {
            var p = Read(Version1);

            Assert.AreEqual("hologram", p.FirstIn(SectionId.Right).Widget);
            Assert.AreEqual(1, p.Unplaced.Count);
            Assert.AreEqual("Middle", p.Unplaced[0].Section);
            Assert.AreEqual("battery", p.Unplaced[0].Widgets[0].Widget);
        }

        [Test]
        public void Version2_HasNoSlotsKey_AndRoundTrips()
        {
            string json = HudJson.Write(Read(Version1));

            StringAssert.DoesNotContain("\"slots\"", json);
            StringAssert.Contains("\"version\": 2", json);
            Assert.AreEqual(json, HudJson.Write(Read(json)));
        }

        [Test]
        public void Normalise_SetsAsideCentreAndRepairsIds()
        {
            var p = With("Centre", "clock", "left", "notes", "Left", "battery");
            p.Groups[1].Id = "same";
            p.Groups[2].Id = "same";

            p.Normalise();

            CollectionAssert.AreEqual(new[] { "same", "g-left" }, p.Groups.ConvertAll(g => g.Id));
            Assert.AreEqual("Left", p.Groups[0].Section);
            Assert.AreEqual("Centre", p.Unplaced[0].Section);
        }

        [Test]
        public void GroupsIn_ReturnsOnlyThatSectionInOrder()
        {
            var p = With("Left", "notes", "Right", "clock", "Left", "timers");

            var found = new List<WidgetGroup>(p.GroupsIn(SectionId.Left));

            Assert.AreEqual(2, found.Count);
            Assert.AreEqual("timers", found[1].Widgets[0].Widget);
        }

        [Test]
        public void CopyForTrial_CanBeRearrangedWithoutChangingTheOriginal()
        {
            var p = With("Left", "notes", "Right", "clock");
            p.Normalise();
            string before = HudJson.Write(p);

            var copy = p.CopyForTrial();
            Assert.AreEqual(before, HudJson.Write(copy));
            copy.Groups[0].Section = "TopLeft";
            copy.Groups[0].Widgets.Clear();
            copy.Groups.RemoveAt(1);

            Assert.AreEqual(before, HudJson.Write(p));
        }

        [Test]
        public void Normalise_KeepsANewGroupIdWithinTheContractsLength()
        {
            var widgets = new List<WidgetPlacement> { new WidgetPlacement { Widget = "notes" } };
            var profile = new Profile { Id = "p" };
            for (int i = 0; i < 2; i++)
                profile.Groups.Add(new WidgetGroup { Section = new string('X', 80), Widgets = widgets });
            profile.Normalise();
            Assert.AreEqual("g-" + new string('x', 58), profile.Unplaced[0].Id);
            Assert.AreEqual("g-" + new string('x', 58) + "-2", profile.Unplaced[1].Id);
        }

        [Test]
        public void Normalise_RemovesEmptyPlacementsAndRepairsOptions()
        {
            var p = With("TopLeft", "clock", "Left", "", "Right", null);
            p.Groups.Add(null);
            p.Groups.Add(new WidgetGroup { Section = "BottomLeft", Widgets = null });
            p.FirstIn(SectionId.TopLeft).Options = null;

            p.Normalise();

            Assert.AreEqual(1, p.Groups.Count);
            Assert.IsNotNull(p.FirstIn(SectionId.TopLeft).Options);
        }

        [Test]
        public void Normalise_RepairsNulls()
        {
            var p = new Profile { Id = "bench", Name = null, ThemeId = null, Follow = null, Groups = null, Unplaced = null };

            p.Normalise();

            Assert.AreEqual("bench", p.Name);
            Assert.AreEqual("aegis", p.ThemeId);
            Assert.IsNotNull(p.Follow);
            Assert.IsNotNull(p.Unplaced);
            Assert.AreEqual(0, p.Groups.Count);
        }

        [Test]
        public void Normalise_ClampsFollowSettings()
        {
            var p = With();
            p.Follow.Distance = 99f;

            p.Normalise();

            Assert.AreEqual(FollowSettings.MaxDistance, p.Follow.Distance);
        }

        [Test]
        public void Option_ReturnsValueOrFallback()
        {
            var w = new WidgetPlacement { Widget = "notes" };
            w.Options["list"] = "Bench";
            w.Options["blank"] = "";

            Assert.AreEqual("Bench", w.Option("list", "x"));
            Assert.AreEqual("x", w.Option("blank", "x"));
            Assert.AreEqual("x", w.Option("missing", "x"));

            w.Options = null;
            Assert.AreEqual("x", w.Option("list", "x"));
        }
    }
}
