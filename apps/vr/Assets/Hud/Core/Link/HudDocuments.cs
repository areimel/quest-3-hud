using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// The mapping between the headset's content and sync documents (protocol section 5). Writing cleans
    /// to the wire limits (HudDocumentCleaning.cs) and never changes what it is given; reading is in
    /// HudDocumentRead.cs.
    /// Timer times: an offset of 0 gives the local body, the one to hash; the measured clock offset
    /// (PC time minus headset time) gives the body to send.
    /// </summary>
    public static partial class HudDocuments
    {
        const string NotesWidget = "notes", PageOption = "page", ListOption = "list", PictureField = "picture";

        const int MaxTimerLabel = 40, MaxPlaceName = 120, MaxScanLabel = 80, MaxNoteListName = 24;
        const long MinTimerMs = 1000, MaxTimerMs = 86400000;
        const double MaxScanDistance = 1000;
        const int MaxProfileName = 64, MaxGroups = 32, MaxGroupWidgets = 8, MaxOptions = 16;
        const int MaxOptionKey = 32, MaxOptionValue = 80, MaxGroupId = 64, MaxSectionName = 64, MaxWidgetId = 32;

        // ---- Writing

        /// <summary>The body of a document this headset holds, or null if it holds no such document.</summary>
        public static JObject Write(string documentId, HudContent content, long offsetMs)
        {
            string part = DocumentIds.PartOf(documentId);
            switch (DocumentIds.KindOf(documentId))
            {
                case DocumentIds.ProfileKind:
                    foreach (Profile p in content.Profiles)
                        if (p != null && SameId(p.Id, part)) return Write(p);
                    return null;
                case DocumentIds.NotesKind:
                    foreach (NoteList list in content.State.Notes.Lists)
                        if (list != null && SameId(list.Id, part)) return Write(list);
                    return null;
                case DocumentIds.Timer: return Write(content.State.Timer, offsetMs);
                case DocumentIds.Weather: return Write(content.State.Weather);
                case DocumentIds.Prefs: return WritePrefs(content.State);
                case DocumentIds.ScanKind:
                    foreach (ScanEntry e in content.Scans)
                        if (e != null && SameId(e.Id, part)) return Write(e, content.PictureOf?.Invoke(e));
                    return null;
                default: return null;
            }
        }

        public static JObject Write(Profile profile)
        {
            // A new object all the way down: Normalise must not touch the profile in use.
            var copy = new Profile
            {
                Id = profile.Id,
                Name = LineText.Flat(profile.Name, MaxProfileName),
                ThemeId = LineText.Truncate(profile.ThemeId ?? "", MaxProfileName),
                Follow = CleanFollow(profile.Follow),
                Groups = CopyGroups(profile.Groups),
                Unplaced = CopyGroups(profile.Unplaced)
            };
            copy.Normalise();
            if (copy.Groups.Count > MaxGroups) copy.Groups.RemoveRange(MaxGroups, copy.Groups.Count - MaxGroups);
            if (copy.Unplaced.Count > MaxGroups) copy.Unplaced.RemoveRange(MaxGroups, copy.Unplaced.Count - MaxGroups);
            return ToObject(copy);
        }

        public static JObject Write(NoteList list)
        {
            var clean = new NoteList { Id = list.Id, Name = LineText.Joined(list.Name, MaxNoteListName) };
            if (clean.Name.Length == 0) clean.Name = "To-do";
            foreach (NoteLine line in list.Lines)
            {
                if (clean.Lines.Count >= NotesBook.MaxLinesPerList) break;
                string text = line == null ? "" : LineText.Joined(line.Text, NotesBook.MaxLineLength);
                if (text.Length > 0)
                    clean.Lines.Add(new NoteLine
                        { Text = text, IsCheckbox = line.IsCheckbox, Done = line.IsCheckbox && line.Done });
            }
            return ToObject(clean);
        }

        /// <param name="offsetMs">0 for the local body; the clock offset for the body to send.</param>
        public static JObject Write(TimerState timer, long offsetMs)
        {
            var clean = new TimerState
            {
                Mode = timer.Mode,
                Running = timer.Running,
                DurationMs = Clamp(timer.DurationMs, MinTimerMs, MaxTimerMs),
                AnchorUtcMs = ToWire(timer.AnchorUtcMs, offsetMs),
                AccumulatedMs = Math.Max(0, timer.AccumulatedMs),
                Label = LineText.Flat(timer.Label, MaxTimerLabel),
                Phase = timer.Phase,
                WorkMs = Clamp(timer.WorkMs, MinTimerMs, MaxTimerMs),
                BreakMs = Clamp(timer.BreakMs, MinTimerMs, MaxTimerMs),
                CompletedPomodoros = Math.Max(0, timer.CompletedPomodoros),
                AlertPending = timer.AlertPending,
                AlertDueUtcMs = ToWire(timer.AlertDueUtcMs, offsetMs)
            };
            JObject body = ToObject(clean);
            body.Remove("defaultModeKey");
            return body;
        }

        public static JObject Write(WeatherSettings weather) { return ToObject(Clean(weather)); }

        public static JObject WritePrefs(AppState state)
        {
            string active = ProfileStore.IsSafeId(state.ActiveProfileId) ? state.ActiveProfileId : "workbench";
            float radius = state.Visor == null ? VisorSettings.DefaultCurveRadius : state.Visor.CurveRadius;
            return ToObject(new PrefsBody
            {
                ActiveProfileId = active,
                Use24Hour = state.Use24Hour,
                Brightness = Within(state.Brightness, 0.3f, 1f, 1f),
                EffectsEnabled = state.EffectsEnabled,
                SoundEnabled = state.SoundEnabled,
                BrightRoom = state.BrightRoom,
                Visor = new VisorSettings
                {
                    CurveRadius = Within(radius, VisorSettings.MinCurveRadius, VisorSettings.MaxCurveRadius,
                        VisorSettings.DefaultCurveRadius)
                }
            });
        }

        public static JObject Write(ScanEntry entry, ScanPictureInfo picture)
        {
            var description = CopyDescription(entry.Description);
            var owned = new ScanEntry { Notes = entry.Notes, Tags = entry.Tags };
            owned.CleanNotesAndTags();    // replaces the list, so the entry's own is left alone
            JObject body = ToObject(new ScanBody
            {
                Id = entry.Id,
                SavedUtcMs = Math.Max(0, entry.SavedUtcMs),
                Label = LineText.Flat(entry.Label, MaxScanLabel),
                Confidence = Within(entry.Confidence, 0f, 1f, 0f),
                DistanceMetres = Within(entry.DistanceMetres, 0f, (float)MaxScanDistance, 0f),
                Description = description,
                Notes = owned.Notes,
                Tags = owned.Tags,
                Picture = picture
            });
            ((JObject)body["description"]).Remove("isEmpty");
            return body;
        }

        // ---- Hash, ids, defaults, order

        /// <summary>
        /// A hash of a body that does not depend on the order of its properties. Make it from a local body
        /// (offset 0). A scan's picture metadata is left out: a picture never changes, and it may arrive
        /// after its scan, which must not look like an edit.
        /// </summary>
        public static string Hash(JObject body)
        {
            var sorted = (JObject)Sorted(body);
            sorted.Remove(PictureField);
            return SyncIndex.HashOf(sorted.ToString(Formatting.None));
        }

        /// <summary>
        /// The ids of every document the content holds. A shipped profile counts only once it differs from
        /// the shipped one, or if the index already has it (a reset keeps its entry).
        /// </summary>
        public static List<string> Enumerate(HudContent content, ShippedProfiles shipped, SyncIndex index)
        {
            var ids = new List<string>();
            foreach (Profile p in content.Profiles)
            {
                if (p == null) continue;
                string id = DocumentIds.Profile(p.Id);
                if (!shipped.Matches(p) || index?.Find(id) != null) ids.Add(id);
            }
            foreach (NoteList list in content.State.Notes.Lists)
                if (list != null) ids.Add(DocumentIds.Notes(list.Id));
            ids.Add(DocumentIds.Timer);
            ids.Add(DocumentIds.Weather);
            ids.Add(DocumentIds.Prefs);
            foreach (ScanEntry e in content.Scans)
                if (e != null) ids.Add(DocumentIds.Scan(e.Id));
            ids.RemoveAll(id => !DocumentIds.IsValid(id));
            ids.Sort(DocumentIds.Compare);
            return ids;
        }

        /// <summary>
        /// Whether a local body is what the app first makes, so that its revision starts at t = 0
        /// (protocol 6.3). Scans never are.
        /// </summary>
        public static bool IsDefault(string documentId, JObject localBody, ShippedProfiles shipped)
        {
            if (localBody == null) return false;
            JObject first = null;
            switch (DocumentIds.KindOf(documentId))
            {
                case DocumentIds.ProfileKind:
                    return shipped.IsShipped(DocumentIds.PartOf(documentId))
                        && shipped.Matches(ReadProfile(documentId, localBody, null, null).Value);
                case DocumentIds.NotesKind:
                    foreach (NoteList list in NotesBook.CreateDefault().Lists)
                        if (SameId(list.Id, DocumentIds.PartOf(documentId))) first = Write(list);
                    break;
                case DocumentIds.Timer: first = Write(new TimerState(), 0); break;
                case DocumentIds.Weather: first = Write(new WeatherSettings()); break;
                case DocumentIds.Prefs: first = WritePrefs(new AppState()); break;
            }
            return first != null && Hash(first) == Hash(localBody);
        }

        /// <summary>
        /// The order to apply a <c>sync.docs</c> message in: by kind, upserts before tombstones, then by id
        /// (protocol 7.4). Profiles come before prefs, which may name a new one.
        /// </summary>
        public static List<LinkDocument> InApplyOrder(IEnumerable<LinkDocument> documents)
        {
            var ordered = new List<LinkDocument>(documents);
            ordered.Sort((a, b) =>
            {
                int byKind = DocumentIds.OrderOf(a.Id).CompareTo(DocumentIds.OrderOf(b.Id));
                if (byKind != 0) return byKind;
                int byDeleted = a.Deleted.CompareTo(b.Deleted);
                return byDeleted != 0 ? byDeleted : string.CompareOrdinal(a.Id, b.Id);
            });
            return ordered;
        }

        /// <summary>
        /// True for a tombstone that must not be carried out: a shipped profile, the last profile or the
        /// last note list. The headset keeps its copy and restamps it (protocol 6.4).
        /// </summary>
        public static bool RefusesDelete(string documentId, HudContent content, ShippedProfiles shipped)
        {
            string part = DocumentIds.PartOf(documentId);
            switch (DocumentIds.KindOf(documentId))
            {
                case DocumentIds.ProfileKind:
                    if (shipped.IsShipped(part)) return true;
                    return content.Profiles.Count <= 1 && content.Profiles.Count > 0 && SameId(content.Profiles[0].Id, part);
                case DocumentIds.NotesKind:
                    var lists = content.State.Notes.Lists;
                    return lists.Count == 1 && SameId(lists[0].Id, part);
                default: return false;
            }
        }
    }
}
