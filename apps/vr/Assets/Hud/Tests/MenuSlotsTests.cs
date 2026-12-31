using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class MenuSlotsTests
    {
        private static readonly string[] Ids = { "standard", "scan" };
        private static readonly string[] Names = { "Plain", "Look" };

        [Test]
        public void Modes_AreFiveFixedSlots()
        {
            var slots = MenuSlots.Modes(Ids, Names, "scan");

            CollectionAssert.AreEqual(new[] { "standard", "scan", "highlight", "thermal", "night-vision" },
                slots.Select(s => s.Id));
            CollectionAssert.AreEqual(new[] { "Plain", "Look", "Tracking", "Thermal", "Night vision" },
                slots.Select(s => s.Label));
            CollectionAssert.AreEqual(
                new[]
                {
                    MenuSlotKind.Mode, MenuSlotKind.Mode, MenuSlotKind.Mode,
                    MenuSlotKind.ComingSoon, MenuSlotKind.ComingSoon
                },
                slots.Select(s => s.Kind));
            CollectionAssert.AreEqual(new[] { true, true, false, false, false }, slots.Select(s => s.Enabled));
            CollectionAssert.AreEqual(new[] { false, true, false, false, false }, slots.Select(s => s.Current));
        }

        [Test]
        public void Modes_UseFallbackLabelsWhenNothingIsRegistered()
        {
            var slots = MenuSlots.Modes(new string[0], new string[0], null);

            CollectionAssert.AreEqual(new[] { "Standard", "Scan", "Tracking", "Thermal", "Night vision" },
                slots.Select(s => s.Label));
            Assert.IsFalse(slots.Any(s => s.Enabled || s.Current));
        }

        [Test]
        public void Modes_HighlightGoesLiveOnceRegisteredAndIsStillCalledTracking()
        {
            var slot = MenuSlots.Modes(new[] { "highlight" }, new[] { "Highlight" }, "highlight")[2];

            Assert.IsTrue(slot.Enabled);
            Assert.IsTrue(slot.Current);
            Assert.That(slot.Label, Is.EqualTo("Tracking"));
        }

        [Test]
        public void Modes_AComingSoonSlotStaysGreyedEvenIfRegistered()
        {
            var slot = MenuSlots.Modes(new[] { "thermal" }, new[] { "Heat" }, "standard")[3];

            Assert.IsFalse(slot.Enabled);
            Assert.That(slot.Label, Is.EqualTo("Heat"));
        }

        [Test]
        public void Modes_AppendOtherRegisteredModesUpToTheMost()
        {
            string[] ids = { "standard", "a", "b", "c", "d" };

            var slots = MenuSlots.Modes(ids, new[] { "Standard", "A", "B", "C", "D" }, "b");

            Assert.That(slots.Count, Is.EqualTo(MenuSlots.MaxSlots));
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, slots.Skip(5).Select(s => s.Id));
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, slots.Skip(5).Select(s => s.Label));
            Assert.IsTrue(slots.Skip(5).All(s => s.Enabled && s.Kind == MenuSlotKind.Mode));
            Assert.IsTrue(slots[6].Current);
        }

        [Test]
        public void Profiles_FollowTheStoreAndFallBackToTheId()
        {
            var slots = MenuSlots.Profiles(new[] { "desk", "walk", "rest" }, new[] { "Desk", "", null }, "walk");

            CollectionAssert.AreEqual(new[] { "desk", "walk", "rest" }, slots.Select(s => s.Id));
            CollectionAssert.AreEqual(new[] { "Desk", "walk", "rest" }, slots.Select(s => s.Label));
            CollectionAssert.AreEqual(new[] { false, true, false }, slots.Select(s => s.Current));
            Assert.IsTrue(slots.All(s => s.Enabled && s.Kind == MenuSlotKind.Profile));
        }

        [Test]
        public void Profiles_AreCutAtTheMost()
        {
            string[] ids = Enumerable.Range(0, 11).Select(i => "p" + i).ToArray();

            var slots = MenuSlots.Profiles(ids, ids, "p0");

            CollectionAssert.AreEqual(ids.Take(MenuSlots.MaxSlots), slots.Select(s => s.Id));
        }

        [Test]
        public void Settings_DefaultToModesOnTheLeftAndProfilesOnTheRight()
        {
            var menus = new AppState().Menus;

            Assert.That(menus.Left, Is.EqualTo(StickMenu.Modes));
            Assert.That(menus.Right, Is.EqualTo(StickMenu.Profiles));
        }

        [Test]
        public void Settings_UnknownNumbersGoBackToThatSidesDefault()
        {
            var menus = new MenuSettings { Left = (StickMenu)7, Right = (StickMenu)(-1) };

            menus.Normalise();

            Assert.That(menus.Left, Is.EqualTo(StickMenu.Modes));
            Assert.That(menus.Right, Is.EqualTo(StickMenu.Profiles));
        }

        [Test]
        public void Settings_AreSavedAndAMissingSetIsReplaced()
        {
            var state = new AppState { Menus = new MenuSettings { Left = StickMenu.Off, Right = StickMenu.Modes } };
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(state), out AppState read));
            Assert.That(read.Menus.Left, Is.EqualTo(StickMenu.Off));
            Assert.That(read.Menus.Right, Is.EqualTo(StickMenu.Modes));

            var empty = new AppState { Menus = null };
            empty.Normalise();
            Assert.IsNotNull(empty.Menus);
        }
    }
}
