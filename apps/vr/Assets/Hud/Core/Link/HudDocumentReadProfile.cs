using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>The parts of reading a <c>profile/&lt;id&gt;</c> body.</summary>
    public static partial class HudDocuments
    {
        static FollowSettings ReadFollow(BodyCheck check, JObject json)
        {
            Func<string, float, float, float> number = (name, min, max) =>
                (float)check.Number(json, name, "follow." + name, Bound(min), Bound(max));
            return new FollowSettings
            {
                Mode = check.Choice<FollowMode>(json, "mode", "follow.mode"),
                SwayStrength = number("swayStrength", FollowSettings.MinSwayStrength, FollowSettings.MaxSwayStrength),
                DeadZoneDegrees = number("deadZoneDegrees", FollowSettings.MinDeadZoneDegrees, FollowSettings.MaxDeadZoneDegrees),
                PitchDeadZoneDegrees = number("pitchDeadZoneDegrees", FollowSettings.MinPitchDeadZoneDegrees, FollowSettings.MaxPitchDeadZoneDegrees),
                EaseSeconds = number("easeSeconds", FollowSettings.MinEaseSeconds, FollowSettings.MaxEaseSeconds),
                Distance = number("distance", FollowSettings.MinDistance, FollowSettings.MaxDistance),
                Scale = number("scale", FollowSettings.MinScale, FollowSettings.MaxScale)
            };
        }

        static List<WidgetGroup> ReadGroups(BodyCheck check, JObject body, string name, bool placed,
            HashSet<string> ids)
        {
            var groups = new List<WidgetGroup>();
            foreach (JToken token in check.List(body, name, name, LinkLimits.MaxGroups))
            {
                JObject json = check.Child(token, name);
                var group = new WidgetGroup
                {
                    Id = check.Text(json, "id", name + ".id", LinkLimits.MaxGroupIdLength, 1),
                    Section = check.Text(json, "section", name + ".section", LinkLimits.MaxSectionNameLength)
                };
                if (!ids.Add(group.Id)) check.Invalid(name, "two groups have one id");
                if (placed && (group.Section == SectionId.Centre.ToString()
                    || Array.IndexOf(Enum.GetNames(typeof(SectionId)), group.Section) < 0))
                    check.Invalid(name + ".section", "unknown value");

                JArray widgets = check.List(json, "widgets", name + ".widgets", LinkLimits.MaxGroupWidgets);
                if (widgets.Count == 0) check.Invalid(name + ".widgets", "empty");
                foreach (JToken item in widgets)
                {
                    JObject widget = check.Child(item, name + ".widgets");
                    var placement = new WidgetPlacement
                        { Widget = check.Text(widget, "widget", name + ".widgets.widget", LinkLimits.MaxWidgetIdLength, 1) };
                    ReadOptions(check, widget, placement, name + ".widgets.options");
                    group.Widgets.Add(placement);
                }
                groups.Add(group);
            }
            return groups;
        }

        static void ReadOptions(BodyCheck check, JObject widget, WidgetPlacement placement, string path)
        {
            // Keys are content, so no path goes past "options".
            JObject options = check.Child(widget, "options", path);
            // A property that is null counts as absent (protocol 1).
            var given = new List<JProperty>();
            foreach (JProperty property in options.Properties())
                if (property.Value.Type != JTokenType.Null) given.Add(property);
            if (given.Count > LinkLimits.MaxOptions) check.TooMany(path, LinkLimits.MaxOptions);
            foreach (JProperty pair in given)
            {
                if (pair.Name.Length == 0) check.Invalid(path, "an option key is empty");
                else if (pair.Name.Length > LinkLimits.MaxOptionKeyLength) check.TooLong(path, LinkLimits.MaxOptionKeyLength);
                string value = check.TextOf(pair.Value, path, LinkLimits.MaxOptionValueLength);
                if (placement.Widget != NotesWidget || pair.Name != PageOption) placement.Options[pair.Name] = value;
            }
        }

        /// <summary>
        /// A notes widget keeps the page it shows when the same group id and position still hold a notes
        /// widget of the same list (protocol 5.3).
        /// </summary>
        static void KeepPages(Profile incoming, Profile existing)
        {
            if (existing == null) return;
            var held = new Dictionary<string, WidgetGroup>(StringComparer.Ordinal);
            foreach (var groups in new[] { existing.Groups, existing.Unplaced })
                if (groups != null)
                    foreach (WidgetGroup group in groups)
                        if (group?.Id != null) held[group.Id] = group;

            foreach (var groups in new[] { incoming.Groups, incoming.Unplaced })
                foreach (WidgetGroup group in groups)
                {
                    WidgetGroup old;
                    if (!held.TryGetValue(group.Id, out old) || old.Widgets == null) continue;
                    for (int i = 0; i < group.Widgets.Count && i < old.Widgets.Count; i++)
                    {
                        WidgetPlacement now = group.Widgets[i], before = old.Widgets[i];
                        if (now.Widget != NotesWidget || before?.Widget != NotesWidget) continue;
                        string page = before.Option(PageOption, null);
                        if (page != null && string.Equals(now.Option(ListOption, ""), before.Option(ListOption, ""),
                            StringComparison.OrdinalIgnoreCase))
                            now.Options[PageOption] = page;
                    }
                }
        }
    }
}
