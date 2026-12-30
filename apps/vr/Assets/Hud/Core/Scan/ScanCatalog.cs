using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Hud.Core
{
    /// <summary>One saved scan.</summary>
    public sealed class ScanEntry
    {
        public const int MaxNotesLength = 400;
        public const int MaxTags = 8;
        public const int MaxTagLength = 24;

        public string Id { get; set; } = "";
        public long SavedUtcMs { get; set; }
        public string Label { get; set; } = "";
        public float Confidence { get; set; }

        /// <summary>0 when unknown.</summary>
        public float DistanceMetres { get; set; }

        public ScanDescription Description { get; set; } = new ScanDescription();

        /// <summary>A bare file name in the catalog's folder; empty when there is no picture.</summary>
        public string ImageFile { get; set; } = "";

        /// <summary>The wearer's own words about it; may run over several lines.</summary>
        public string Notes { get; set; } = "";

        /// <summary>Lowercase, without repeats.</summary>
        public List<string> Tags { get; set; } = new List<string>();

        /// <summary>Trims and limits <see cref="Notes"/> and <see cref="Tags"/>, which the PC app can edit.</summary>
        public void CleanNotesAndTags()
        {
            Notes = LineText.Block(Notes, MaxNotesLength);
            var kept = new List<string>();
            if (Tags != null)
                foreach (string tag in Tags)
                {
                    string clean = LineText.Flat(tag, MaxTagLength).ToLowerInvariant();
                    if (clean.Length > 0 && kept.Count < MaxTags && !kept.Contains(clean)) kept.Add(clean);
                }
            Tags = kept;
        }

        [JsonIgnore]
        public string Title { get { return ScanFormat.Title(Label, Description); } }
    }

    /// <summary>The wearer's saved scans, newest first.</summary>
    public sealed class ScanCatalog
    {
        public const int CurrentVersion = 1;
        public const int MaxEntries = 200;

        public int Version { get; set; } = CurrentVersion;
        public List<ScanEntry> Entries { get; set; } = new List<ScanEntry>();

        /// <summary>
        /// Saves a scan at the front. Returns the entries this pushed out (past the cap, or an older
        /// one with the same id but another picture) so that their pictures can be deleted.
        /// </summary>
        public List<ScanEntry> Add(ScanResult result, string id, long nowUtcMs, string imageFile)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A scan needs an id.", nameof(id));

            var entry = new ScanEntry
            {
                Id = id,
                SavedUtcMs = nowUtcMs,
                Label = result.Label ?? "",
                Confidence = result.Confidence,
                DistanceMetres = result.DistanceMetres,
                Description = Copy(result.Description),
                ImageFile = imageFile ?? ""
            };

            if (Entries == null) Entries = new List<ScanEntry>();
            var dropped = new List<ScanEntry>();
            ScanEntry old = Remove(id);
            // One with the same picture is not reported, or the caller would delete the new one's.
            if (old != null && !string.Equals(old.ImageFile, entry.ImageFile, StringComparison.Ordinal))
                dropped.Add(old);
            Entries.Insert(0, entry);
            while (Entries.Count > MaxEntries)
            {
                ScanEntry last = Entries[Entries.Count - 1];
                Entries.RemoveAt(Entries.Count - 1);
                if (last != null) dropped.Add(last);
            }
            return dropped;
        }

        /// <summary>The removed entry, so that its picture can be deleted; null if there is none.</summary>
        public ScanEntry Remove(string id)
        {
            ScanEntry entry = Find(id);
            if (entry != null) Entries.Remove(entry);
            return entry;
        }

        public ScanEntry Find(string id)
        {
            if (id == null || Entries == null) return null;
            return Entries.Find(e => e != null && string.Equals(e.Id, id, StringComparison.Ordinal));
        }

        /// <summary>Repairs a loaded catalog: no nulls, one entry per id, newest first, within the cap.</summary>
        public void Normalise()
        {
            Version = CurrentVersion;
            var sorted = new List<ScanEntry>();
            if (Entries != null)
                foreach (ScanEntry e in Entries)
                {
                    if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                    // Insertion sort: stable, so entries saved in the same millisecond keep their order.
                    int at = sorted.Count;
                    while (at > 0 && sorted[at - 1].SavedUtcMs < e.SavedUtcMs) at--;
                    sorted.Insert(at, e);
                }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kept = new List<ScanEntry>();
            foreach (ScanEntry e in sorted)
            {
                if (kept.Count >= MaxEntries || !seen.Add(e.Id)) continue;
                if (e.Label == null) e.Label = "";
                if (e.ImageFile == null) e.ImageFile = "";
                if (e.Description == null) e.Description = new ScanDescription();
                e.Description.Normalise();
                e.CleanNotesAndTags();
                kept.Add(e);
            }
            Entries = kept;
        }

        static ScanDescription Copy(ScanDescription from)
        {
            var copy = new ScanDescription();
            if (from != null)
            {
                copy.Name = from.Name;
                copy.Category = from.Category;
                copy.Summary = from.Summary;
                if (from.Details != null) copy.Details = new List<string>(from.Details);
            }
            copy.Normalise();
            return copy;
        }
    }
}
