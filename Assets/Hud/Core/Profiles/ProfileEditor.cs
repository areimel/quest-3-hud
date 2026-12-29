using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Whether a widget supports a section form, and the least room it needs there.</summary>
    public delegate bool WidgetFit(string widgetId, SlotSize form, out float minWidth, out float minHeight);

    /// <summary>The outcome of an edit. A refused edit leaves the profile untouched.</summary>
    public struct EditResult
    {
        public bool Ok { get; private set; }
        /// <summary>A sentence for the wearer; empty when the edit was made.</summary>
        public string Reason { get; private set; }

        public static EditResult Success() { return new EditResult { Ok = true, Reason = "" }; }
        public static EditResult Refused(string reason) { return new EditResult { Ok = false, Reason = reason }; }
    }

    /// <summary>Every change to the groups of a profile, checked before anything is touched.</summary>
    public static class ProfileEditor
    {
        public const string NoRoom = "No room in that section.";
        public const string CannotGoThere = "That widget cannot go there.";
        public const string KeptClear = "The centre is kept clear.";
        public const string NoSuchGroup = "That group is no longer there.";
        public const string NoSuchWidget = "That widget is no longer there.";
        public const string AlreadyThere = "It is already there.";
        public const string CannotMoveFurther = "It cannot move further that way.";

        /// <summary>Moves a whole group to the end of another section.</summary>
        public static EditResult MoveGroup(Profile profile, string groupId, SectionId target, WidgetFit fit)
        {
            var group = Find(profile, groupId);
            if (group == null) return EditResult.Refused(NoSuchGroup);
            if (IsIn(profile, group, target)) return EditResult.Refused(AlreadyThere);
            var check = CanHold(profile, target, group.Widgets, fit);
            if (!check.Ok) return check;

            profile.Groups.Remove(group);
            group.Section = target.ToString();
            profile.Groups.Add(group);
            return EditResult.Success();
        }

        /// <summary>Moves one widget to the end of another group.</summary>
        public static EditResult MoveWidget(Profile profile, string groupId, int index, string targetGroupId, WidgetFit fit)
        {
            var source = Find(profile, groupId);
            var target = Find(profile, targetGroupId);
            if (source == null || target == null) return EditResult.Refused(NoSuchGroup);
            if (!HasWidget(source, index)) return EditResult.Refused(NoSuchWidget);
            if (ReferenceEquals(source, target)) return EditResult.Refused(AlreadyThere);
            SectionId section;
            if (!TrySection(target, out section)) return EditResult.Refused(CannotGoThere);
            var widget = source.Widgets[index];
            var check = CanHold(profile, section, new[] { widget }, fit);
            if (!check.Ok) return check;

            target.Widgets.Add(widget);
            TakeOut(profile, source, index);
            return EditResult.Success();
        }

        /// <summary>Moves one widget into a new group of its own in <paramref name="target"/>.</summary>
        public static EditResult MoveWidgetToSection(Profile profile, string groupId, int index, SectionId target, WidgetFit fit)
        {
            var source = Find(profile, groupId);
            if (source == null) return EditResult.Refused(NoSuchGroup);
            if (!HasWidget(source, index)) return EditResult.Refused(NoSuchWidget);
            if (source.Widgets.Count == 1 && IsIn(profile, source, target)) return EditResult.Refused(AlreadyThere);
            var widget = source.Widgets[index];
            var check = CanHold(profile, target, new[] { widget }, fit);
            if (!check.Ok) return check;

            var group = NewGroup(profile, target, widget);
            TakeOut(profile, source, index);
            profile.Groups.Add(group);
            return EditResult.Success();
        }

        /// <summary>Moves a group <paramref name="delta"/> places among the groups of its section.</summary>
        public static EditResult Reorder(Profile profile, string groupId, int delta)
        {
            var group = Find(profile, groupId);
            if (group == null) return EditResult.Refused(NoSuchGroup);
            SectionId section;
            if (!TrySection(group, out section)) return EditResult.Refused(CannotMoveFurther);
            var peers = new List<WidgetGroup>(profile.GroupsIn(section));
            var places = new List<int>();
            foreach (var peer in peers) places.Add(profile.Groups.IndexOf(peer));
            if (!Shift(peers, peers.IndexOf(group), delta)) return EditResult.Refused(CannotMoveFurther);

            for (int i = 0; i < places.Count; i++) profile.Groups[places[i]] = peers[i];
            return EditResult.Success();
        }

        /// <summary>Moves a widget <paramref name="delta"/> places within its group.</summary>
        public static EditResult ReorderWidget(Profile profile, string groupId, int index, int delta)
        {
            var group = Find(profile, groupId);
            if (group == null) return EditResult.Refused(NoSuchGroup);
            if (!HasWidget(group, index)) return EditResult.Refused(NoSuchWidget);
            return Shift(group.Widgets, index, delta) ? EditResult.Success() : EditResult.Refused(CannotMoveFurther);
        }

        /// <summary>Adds a widget to the last group of a section, creating one if it is empty.</summary>
        public static EditResult AddWidget(Profile profile, SectionId section, string widgetId, WidgetFit fit)
        {
            if (string.IsNullOrEmpty(widgetId)) return EditResult.Refused(CannotGoThere);
            var widget = new WidgetPlacement { Widget = widgetId };
            var check = CanHold(profile, section, new[] { widget }, fit);
            if (!check.Ok) return check;

            WidgetGroup last = null;
            foreach (var group in profile.GroupsIn(section)) last = group;
            if (last != null) last.Widgets.Add(widget);
            else profile.Groups.Add(NewGroup(profile, section, widget));
            return EditResult.Success();
        }

        public static EditResult RemoveWidget(Profile profile, string groupId, int index)
        {
            var group = Find(profile, groupId);
            if (group == null) return EditResult.Refused(NoSuchGroup);
            if (!HasWidget(group, index)) return EditResult.Refused(NoSuchWidget);
            TakeOut(profile, group, index);
            return EditResult.Success();
        }

        public static EditResult RemoveGroup(Profile profile, string groupId)
        {
            var group = Find(profile, groupId);
            if (group == null) return EditResult.Refused(NoSuchGroup);
            profile.Groups.Remove(group);
            return EditResult.Success();
        }

        /// <summary>Appends every widget of the source group to the target group and removes the source.</summary>
        public static EditResult MergeGroups(Profile profile, string sourceGroupId, string targetGroupId, WidgetFit fit)
        {
            var source = Find(profile, sourceGroupId);
            var target = Find(profile, targetGroupId);
            if (source == null || target == null) return EditResult.Refused(NoSuchGroup);
            if (ReferenceEquals(source, target)) return EditResult.Refused(AlreadyThere);
            SectionId section;
            if (!TrySection(target, out section)) return EditResult.Refused(CannotGoThere);
            var check = CanHold(profile, section, source.Widgets, fit);
            if (!check.Ok) return check;

            target.Widgets.AddRange(source.Widgets);
            profile.Groups.Remove(source);
            return EditResult.Success();
        }

        /// <summary>
        /// Whether <paramref name="incoming"/> can join what the section already holds. Residents that
        /// <paramref name="fit"/> rejects (an unknown widget) are not shown, so they take no room.
        /// </summary>
        static EditResult CanHold(Profile profile, SectionId target, IReadOnlyList<WidgetPlacement> incoming, WidgetFit fit)
        {
            var spec = SectionLayout.Get(target);
            if (spec.OverlayOnly) return EditResult.Refused(KeptClear);

            var sizes = new List<FlatRect>();
            float width, height;
            foreach (var group in profile.GroupsIn(target))
                foreach (var widget in group.Widgets)
                {
                    bool arriving = false;
                    for (int i = 0; i < incoming.Count; i++) arriving |= ReferenceEquals(incoming[i], widget);
                    if (!arriving && fit(widget.Widget, spec.Form, out width, out height))
                        sizes.Add(new FlatRect { Width = width, Height = height });
                }
            for (int i = 0; i < incoming.Count; i++)
            {
                if (!fit(incoming[i].Widget, spec.Form, out width, out height)) return EditResult.Refused(CannotGoThere);
                sizes.Add(new FlatRect { Width = width, Height = height });
            }
            return SectionFlow.Arrange(spec, sizes) == null ? EditResult.Refused(NoRoom) : EditResult.Success();
        }

        static WidgetGroup Find(Profile profile, string groupId)
        {
            foreach (var group in profile.Groups)
                if (group.Id == groupId) return group;
            return null;
        }

        static bool TrySection(WidgetGroup group, out SectionId section)
        {
            section = SectionId.TopLeft;
            return group.Section != null && SectionLayout.TryParse(group.Section, out section);
        }

        static bool IsIn(Profile profile, WidgetGroup group, SectionId section)
        {
            SectionId current;
            return TrySection(group, out current) && current == section;
        }

        static bool HasWidget(WidgetGroup group, int index) { return index >= 0 && index < group.Widgets.Count; }

        static WidgetGroup NewGroup(Profile profile, SectionId section, WidgetPlacement widget)
        {
            return new WidgetGroup
            {
                Id = profile.NewGroupId(section),
                Section = section.ToString(),
                Widgets = new List<WidgetPlacement> { widget }
            };
        }

        /// <summary>Removes a widget, and its group once that is empty.</summary>
        static void TakeOut(Profile profile, WidgetGroup group, int index)
        {
            group.Widgets.RemoveAt(index);
            if (group.Widgets.Count == 0) profile.Groups.Remove(group);
        }

        /// <summary>Moves an item, stopping at the ends. False if it would not move at all.</summary>
        static bool Shift<T>(List<T> list, int index, int delta)
        {
            int to = index + delta;
            if (to < 0) to = 0;
            if (to > list.Count - 1) to = list.Count - 1;
            if (index < 0 || to == index) return false;
            T item = list[index];
            list.RemoveAt(index);
            list.Insert(to, item);
            return true;
        }
    }
}
