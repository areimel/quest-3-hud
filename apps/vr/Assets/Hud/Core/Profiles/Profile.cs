using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>One widget in a group, with its view options (for example which notes list).</summary>
    public sealed class WidgetPlacement
    {
        public string Widget { get; set; } = "";
        public Dictionary<string, string> Options { get; set; } = new Dictionary<string, string>();

        public string Option(string key, string fallback)
        {
            string v;
            return Options != null && Options.TryGetValue(key, out v) && !string.IsNullOrEmpty(v) ? v : fallback;
        }
    }

    /// <summary>Widgets that sit in one section and move as one unit.</summary>
    public sealed class WidgetGroup
    {
        public string Id { get; set; } = "";
        /// <summary>A <see cref="SectionId"/> name. A string, so unknown values survive a load and save.</summary>
        public string Section { get; set; } = "";
        public List<WidgetPlacement> Widgets { get; set; } = new List<WidgetPlacement>();
    }

    /// <summary>
    /// A HUD arrangement: theme, follow behaviour and which widget groups sit in which section.
    /// Holds arrangement only. Content (notes, timer, weather location) lives in <see cref="AppState"/>.
    /// </summary>
    public sealed class Profile
    {
        public const int CurrentVersion = 2;

        public int Version { get; set; } = CurrentVersion;
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string ThemeId { get; set; } = "aegis";
        public FollowSettings Follow { get; set; } = new FollowSettings();
        public List<WidgetGroup> Groups { get; set; } = new List<WidgetGroup>();
        /// <summary>Groups naming a section that cannot hold them. Saved so nothing is lost, never shown.</summary>
        public List<WidgetGroup> Unplaced { get; set; } = new List<WidgetGroup>();
        /// <summary>Version 1 input, keyed by slot name. Null after <see cref="Normalise"/>.</summary>
        public Dictionary<string, WidgetPlacement> Slots { get; set; }

        public bool ShouldSerializeUnplaced() { return Unplaced != null && Unplaced.Count > 0; }

        public IEnumerable<WidgetGroup> GroupsIn(SectionId section)
        {
            if (Groups == null) yield break;
            foreach (var group in Groups)
            {
                SectionId id;
                if (group != null && group.Section != null && SectionLayout.TryParse(group.Section, out id) && id == section)
                    yield return group;
            }
        }

        /// <summary>Migrates version 1 input and fixes anything a hand-edited or outdated file could get wrong.</summary>
        public void Normalise()
        {
            if (Follow == null) Follow = new FollowSettings();
            Follow.Clamp();
            if (Groups == null) Groups = new List<WidgetGroup>();
            if (Unplaced == null) Unplaced = new List<WidgetGroup>();
            MigrateSlots();
            Tidy(Groups);
            Tidy(Unplaced);
            AssignIds();
            PlaceGroups();
            Version = CurrentVersion;
            if (string.IsNullOrEmpty(Name)) Name = Id;
            if (string.IsNullOrEmpty(ThemeId)) ThemeId = "aegis";
        }

        void MigrateSlots()
        {
            if (Slots == null) return;
            foreach (var kv in Slots)
            {
                if (kv.Value == null) continue;
                Groups.Add(new WidgetGroup { Section = kv.Key, Widgets = new List<WidgetPlacement> { kv.Value } });
            }
            Slots = null;
        }

        static void Tidy(List<WidgetGroup> groups)
        {
            foreach (var group in groups)
            {
                if (group == null) continue;
                if (group.Widgets == null) group.Widgets = new List<WidgetPlacement>();
                group.Widgets.RemoveAll(w => w == null || string.IsNullOrEmpty(w.Widget));
                foreach (var w in group.Widgets)
                    if (w.Options == null) w.Options = new Dictionary<string, string>();
            }
            groups.RemoveAll(g => g == null || g.Widgets.Count == 0);
        }

        /// <summary>Gives every group without a unique id one derived from its section.</summary>
        void AssignIds()
        {
            var all = new List<WidgetGroup>(Groups);
            all.AddRange(Unplaced);
            var used = new HashSet<string>(StringComparer.Ordinal);
            var unnamed = new List<WidgetGroup>();
            foreach (var group in all)
                if (string.IsNullOrEmpty(group.Id) || !used.Add(group.Id)) unnamed.Add(group);
            foreach (var group in unnamed)
            {
                group.Id = FreeId(group.Section, used);
                used.Add(group.Id);
            }
        }

        void PlaceGroups()
        {
            var placed = new List<WidgetGroup>();
            foreach (var group in Groups)
            {
                SectionId id;
                if (group.Section != null && SectionLayout.TryParse(group.Section, out id) && !SectionLayout.Get(id).OverlayOnly)
                {
                    group.Section = id.ToString();
                    placed.Add(group);
                }
                else Unplaced.Add(group);
            }
            Groups = placed;
        }

        static string FreeId(string section, HashSet<string> used)
        {
            // Room for the number within the contract's id length, as the PC leaves it.
            string stem = LineText.Truncate("g-" + (section ?? "").ToLowerInvariant(), LinkLimits.MaxGroupIdLength - 4);
            string id = stem;
            for (int n = 2; used.Contains(id); n++) id = stem + "-" + n;
            return id;
        }

        /// <summary>An id no group in this profile has yet.</summary>
        internal string NewGroupId(SectionId section)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in Groups) used.Add(group.Id ?? "");
            if (Unplaced != null) foreach (var group in Unplaced) used.Add(group.Id ?? "");
            return FreeId(section.ToString(), used);
        }

        /// <summary>
        /// A copy to try an edit on: its groups can be rearranged without changing this profile. The
        /// widget placements themselves are shared, so do not edit their options.
        /// </summary>
        public Profile CopyForTrial()
        {
            var copy = new Profile { Id = Id, Name = Name, ThemeId = ThemeId, Follow = Follow, Unplaced = Unplaced };
            foreach (var group in Groups)
                copy.Groups.Add(new WidgetGroup
                {
                    Id = group.Id, Section = group.Section, Widgets = new List<WidgetPlacement>(group.Widgets)
                });
            return copy;
        }
    }
}
