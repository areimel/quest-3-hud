using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ProfileEditorTests
    {
        private static bool Small(string widget, SlotSize form, out float minWidth, out float minHeight)
        {
            minWidth = 10f;
            minHeight = 10f;
            return true;
        }

        private static bool Huge(string widget, SlotSize form, out float minWidth, out float minHeight)
        {
            minWidth = 100000f;
            minHeight = 100000f;
            return true;
        }

        private static bool NotNotes(string widget, SlotSize form, out float minWidth, out float minHeight)
        {
            minWidth = 10f;
            minHeight = 10f;
            return widget != "notes";
        }

        /// <summary>Group "a" (clock, notes) top left, group "b" (battery) top right.</summary>
        private static Profile Sample()
        {
            var p = new Profile { Id = "p", Name = "P" };
            p.Groups.Add(Group("a", "TopLeft", "clock", "notes"));
            p.Groups.Add(Group("b", "TopRight", "battery"));
            return p;
        }

        private static WidgetGroup Group(string id, string section, params string[] widgets)
        {
            var group = new WidgetGroup { Id = id, Section = section };
            foreach (string w in widgets) group.Widgets.Add(new WidgetPlacement { Widget = w });
            return group;
        }

        private static void AssertRefused(Profile p, EditResult result, string reason)
        {
            Assert.IsFalse(result.Ok);
            Assert.AreEqual(reason, result.Reason);
            Assert.AreEqual(HudJson.Write(Sample()), HudJson.Write(p), "A refused edit changed the profile.");
        }

        [Test]
        public void MoveGroup_MovesAllItsWidgets()
        {
            var p = Sample();

            Assert.IsTrue(ProfileEditor.MoveGroup(p, "a", SectionId.Left, Small).Ok);

            var moved = new System.Collections.Generic.List<WidgetGroup>(p.GroupsIn(SectionId.Left));
            Assert.AreEqual(1, moved.Count);
            Assert.AreEqual(2, moved[0].Widgets.Count);
            Assert.AreEqual("a", moved[0].Id);
        }

        [Test]
        public void Refusals_LeaveTheProfileUnchanged()
        {
            var p = Sample();

            AssertRefused(p, ProfileEditor.MoveGroup(p, "a", SectionId.Left, NotNotes), ProfileEditor.CannotGoThere);
            AssertRefused(p, ProfileEditor.MoveGroup(p, "a", SectionId.Left, Huge), ProfileEditor.NoRoom);
            AssertRefused(p, ProfileEditor.MoveGroup(p, "a", SectionId.Centre, Small), ProfileEditor.KeptClear);
            AssertRefused(p, ProfileEditor.MoveGroup(p, "zz", SectionId.Left, Small), ProfileEditor.NoSuchGroup);
            AssertRefused(p, ProfileEditor.MoveWidget(p, "a", 5, "b", Small), ProfileEditor.NoSuchWidget);
            AssertRefused(p, ProfileEditor.MoveWidget(p, "a", 1, "b", NotNotes), ProfileEditor.CannotGoThere);
            AssertRefused(p, ProfileEditor.MoveWidgetToSection(p, "a", 0, SectionId.Left, Huge), ProfileEditor.NoRoom);
            AssertRefused(p, ProfileEditor.AddWidget(p, SectionId.Left, "clock", Huge), ProfileEditor.NoRoom);
            AssertRefused(p, ProfileEditor.MergeGroups(p, "a", "b", Huge), ProfileEditor.NoRoom);
            AssertRefused(p, ProfileEditor.Reorder(p, "a", 1), ProfileEditor.CannotMoveFurther);
            AssertRefused(p, ProfileEditor.ReorderWidget(p, "a", 0, -1), ProfileEditor.CannotMoveFurther);
        }

        [Test]
        public void MoveWidget_ToAnotherGroup_RemovesAnEmptiedSource()
        {
            var p = Sample();

            Assert.IsTrue(ProfileEditor.MoveWidget(p, "b", 0, "a", Small).Ok);

            Assert.AreEqual(1, p.Groups.Count);
            Assert.AreEqual("battery", p.Groups[0].Widgets[2].Widget);
        }

        [Test]
        public void MoveWidgetToSection_MakesANewGroup()
        {
            var p = Sample();

            Assert.IsTrue(ProfileEditor.MoveWidgetToSection(p, "a", 1, SectionId.Left, Small).Ok);

            Assert.AreEqual(3, p.Groups.Count);
            Assert.AreEqual("g-left", p.Groups[2].Id);
            Assert.AreEqual("notes", p.Groups[2].Widgets[0].Widget);
            Assert.AreEqual(1, p.Groups[0].Widgets.Count);
        }

        [Test]
        public void AddWidget_AppendsToTheLastGroupOrCreatesOne()
        {
            var p = Sample();

            Assert.IsTrue(ProfileEditor.AddWidget(p, SectionId.TopRight, "clock", Small).Ok);
            Assert.IsTrue(ProfileEditor.AddWidget(p, SectionId.Right, "clock", Small).Ok);

            Assert.AreEqual(2, p.Groups[1].Widgets.Count);
            Assert.AreEqual("Right", p.Groups[2].Section);
        }

        [Test]
        public void Reorder_OnlyShufflesGroupsOfThatSection()
        {
            var p = Sample();
            p.Groups.Add(Group("c", "TopLeft", "timers"));

            Assert.IsTrue(ProfileEditor.Reorder(p, "c", -1).Ok);

            CollectionAssert.AreEqual(new[] { "c", "b", "a" }, p.Groups.ConvertAll(g => g.Id));
        }

        [Test]
        public void ReorderRemoveAndMerge()
        {
            var p = Sample();

            Assert.IsTrue(ProfileEditor.ReorderWidget(p, "a", 0, 1).Ok);
            Assert.AreEqual("notes", p.Groups[0].Widgets[0].Widget);

            Assert.IsTrue(ProfileEditor.MergeGroups(p, "b", "a", Small).Ok);
            Assert.AreEqual(1, p.Groups.Count);
            Assert.AreEqual(3, p.Groups[0].Widgets.Count);

            Assert.IsTrue(ProfileEditor.RemoveWidget(p, "a", 0).Ok);
            Assert.AreEqual(2, p.Groups[0].Widgets.Count);
            Assert.IsTrue(ProfileEditor.RemoveGroup(p, "a").Ok);
            Assert.AreEqual(0, p.Groups.Count);
        }
    }
}
