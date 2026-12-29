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
                p.Slots[(SlotId)slotThenWidget[i]] = new WidgetPlacement { Widget = (string)slotThenWidget[i + 1] };
            return p;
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
            Assert.AreEqual(2, p.Slots.Count);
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

            Assert.AreEqual(1, p.Slots.Count);
            Assert.AreEqual("clock", p.At(SlotId.TopLeft).Widget);
        }

        [Test]
        public void Place_AddsAndReplaces()
        {
            var p = With();

            Assert.IsTrue(p.Place(SlotId.Right, "clock", Anywhere));
            Assert.IsTrue(p.Place(SlotId.Right, "timer", Anywhere));

            Assert.AreEqual("timer", p.At(SlotId.Right).Widget);
            Assert.AreEqual(1, p.Slots.Count);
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
            var p = With(SlotId.TopLeft, "clock", SlotId.Left, "", SlotId.Right, null);
            p.Slots[SlotId.BottomLeft] = null;
            p.At(SlotId.TopLeft).Options = null;

            p.Normalise();

            Assert.AreEqual(1, p.Slots.Count);
            Assert.IsNotNull(p.At(SlotId.TopLeft).Options);
        }

        [Test]
        public void Normalise_RepairsNulls()
        {
            var p = new Profile { Id = "bench", Name = null, ThemeId = null, Follow = null, Slots = null };

            p.Normalise();

            Assert.AreEqual("bench", p.Name);
            Assert.AreEqual("aegis", p.ThemeId);
            Assert.IsNotNull(p.Follow);
            Assert.IsNotNull(p.Slots);
            Assert.AreEqual(0, p.Slots.Count);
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
