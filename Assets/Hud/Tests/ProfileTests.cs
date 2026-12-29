using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ProfileTests
    {
        private static bool Anywhere(string widget, SlotId slot) { return true; }

        private static Profile With(params object[] slotThenWidget)
        {
            var p = new Profile { Id = "p", Name = "P" };
            for (int i = 0; i < slotThenWidget.Length; i += 2)
                p.Groups.Add(Group(slotThenWidget[i].ToString(), (string)slotThenWidget[i + 1]));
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
            Assert.AreEqual("Bench", p.At(SlotId.Left).Option("list", "x"));
            Assert.AreEqual(FollowMode.Lazy, p.Follow.Mode);
        }

        [Test]
        public void Version1_KeepsUnknownSlotsAndWidgets()
        {
            var p = Read(Version1);

            Assert.AreEqual("hologram", p.At(SlotId.Right).Widget);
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
        public void LegacyMove_CarriesWholeGroups()
        {
            var p = With();
            p.Groups.Add(Group("TopLeft", "clock", "battery"));

            Assert.IsTrue(p.Move(SlotId.TopLeft, SlotId.TopRight, Anywhere));

            Assert.AreEqual(2, p.Groups[0].Widgets.Count);
            Assert.AreEqual("TopRight", p.Groups[0].Section);
        }

        [Test]
        public void Move_ToEmptySlot_CarriesOptions()
        {
            var p = With(SlotId.TopLeft, "notes");
            p.At(SlotId.TopLeft).Options["list"] = "Bench";

            Assert.IsTrue(p.Move(SlotId.TopLeft, SlotId.Left, Anywhere));

            Assert.IsNull(p.At(SlotId.TopLeft));
            Assert.AreEqual("notes", p.At(SlotId.Left).Widget);
            Assert.AreEqual("Bench", p.At(SlotId.Left).Option("list", "x"));
        }

        [Test]
        public void Move_ToOccupiedSlot_Swaps()
        {
            var p = With(SlotId.TopLeft, "clock", SlotId.TopRight, "timer");

            Assert.IsTrue(p.Move(SlotId.TopLeft, SlotId.TopRight, Anywhere));

            Assert.AreEqual("timer", p.At(SlotId.TopLeft).Widget);
            Assert.AreEqual("clock", p.At(SlotId.TopRight).Widget);
            Assert.AreEqual(2, p.Groups.Count);
        }

        [TestCase("clock")]
        [TestCase("timer")]
        public void Move_RefusedWhenEitherWidgetDoesNotFit(string misfit)
        {
            var p = With(SlotId.TopLeft, "clock", SlotId.Left, "timer");

            Assert.IsFalse(p.Move(SlotId.TopLeft, SlotId.Left, (w, s) => w != misfit));

            Assert.AreEqual("clock", p.At(SlotId.TopLeft).Widget);
            Assert.AreEqual("timer", p.At(SlotId.Left).Widget);
        }

        [Test]
        public void Move_AsksAboutTheDestinationOfEachWidget()
        {
            var p = With(SlotId.TopLeft, "clock", SlotId.Left, "timer");
            var asked = new List<string>();

            p.Move(SlotId.TopLeft, SlotId.Left, (w, s) => { asked.Add(w + ":" + s); return true; });

            CollectionAssert.AreEquivalent(new[] { "clock:Left", "timer:TopLeft" }, asked);
        }

        [Test]
        public void Move_RefusesSameSlotAndEmptySource()
        {
            var p = With(SlotId.TopLeft, "clock");

            Assert.IsFalse(p.Move(SlotId.TopLeft, SlotId.TopLeft, Anywhere));
            Assert.IsFalse(p.Move(SlotId.Right, SlotId.TopLeft, Anywhere));

            Assert.AreEqual(1, p.Groups.Count);
            Assert.AreEqual("clock", p.At(SlotId.TopLeft).Widget);
        }

        [Test]
        public void Place_AddsAndReplaces()
        {
            var p = With();

            Assert.IsTrue(p.Place(SlotId.Right, "clock", Anywhere));
            Assert.IsTrue(p.Place(SlotId.Right, "timer", Anywhere));

            Assert.AreEqual("timer", p.At(SlotId.Right).Widget);
            Assert.AreEqual(1, p.Groups.Count);
        }

        [Test]
        public void Place_RefusesMissingIdAndMisfit()
        {
            var p = With(SlotId.Right, "clock");

            Assert.IsFalse(p.Place(SlotId.Right, null, Anywhere));
            Assert.IsFalse(p.Place(SlotId.Right, "", Anywhere));
            Assert.IsFalse(p.Place(SlotId.Right, "timer", (w, s) => false));

            Assert.AreEqual("clock", p.At(SlotId.Right).Widget);
        }

        [Test]
        public void Clear_ReportsWhetherSomethingWasThere()
        {
            var p = With(SlotId.Right, "clock");

            Assert.IsTrue(p.Clear(SlotId.Right));
            Assert.IsFalse(p.Clear(SlotId.Right));
            Assert.IsNull(p.At(SlotId.Right));
        }

        [Test]
        public void Normalise_RemovesEmptyPlacementsAndRepairsOptions()
        {
            var p = With("TopLeft", "clock", "Left", "", "Right", null);
            p.Groups.Add(null);
            p.Groups.Add(new WidgetGroup { Section = "BottomLeft", Widgets = null });
            p.At(SlotId.TopLeft).Options = null;

            p.Normalise();

            Assert.AreEqual(1, p.Groups.Count);
            Assert.IsNotNull(p.At(SlotId.TopLeft).Options);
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
