using System;
using System.Collections.Generic;
using System.IO;

namespace Hud.Core
{
    /// <summary>
    /// What <see cref="ScanCatalogStore.Merge"/> did to a catalog, with a way back for when the index
    /// cannot be saved.
    /// </summary>
    public sealed class ScanMerge
    {
        ScanDescription oldDescription;
        string oldNotes;
        List<string> oldTags;
        ScanCatalog catalog;

        /// <summary>The entry that was updated or inserted; the cap may already have dropped it again.</summary>
        public ScanEntry Entry { get; private set; }

        /// <summary>False when the catalog is as it was, so there is nothing to save.</summary>
        public bool Changed { get; private set; }

        public bool Added { get; private set; }

        public bool DescriptionChanged { get; private set; }

        /// <summary>Entries the cap pushed out, oldest first. Their pictures are still on disk.</summary>
        public List<ScanEntry> Dropped { get; } = new List<ScanEntry>();

        internal static ScanMerge Update(ScanCatalog catalog, ScanEntry entry, ScanEntry clean)
        {
            var merge = new ScanMerge
            {
                catalog = catalog,
                Entry = entry,
                oldDescription = entry.Description,
                oldNotes = entry.Notes,
                oldTags = entry.Tags,
                DescriptionChanged = !Same(ScanCatalogStore.Cleaned(entry.Description), clean.Description)
            };
            merge.Changed = merge.DescriptionChanged
                || !string.Equals(entry.Notes ?? "", clean.Notes, StringComparison.Ordinal)
                || !Same(entry.Tags, clean.Tags);
            if (merge.Changed)
            {
                // The same object, because the panel and the sync layer may hold it.
                entry.Description = clean.Description;
                entry.Notes = clean.Notes;
                entry.Tags = clean.Tags;
            }
            return merge;
        }

        internal static ScanMerge Insert(ScanCatalog catalog, ScanEntry entry)
        {
            var merge = new ScanMerge
            {
                catalog = catalog, Entry = entry, Added = true, Changed = true, DescriptionChanged = true
            };
            var entries = catalog.Entries;
            int at = 0;
            while (at < entries.Count && entries[at].SavedUtcMs >= entry.SavedUtcMs) at++;
            entries.Insert(at, entry);
            while (entries.Count > ScanCatalog.MaxEntries)
            {
                merge.Dropped.Add(entries[entries.Count - 1]);
                entries.RemoveAt(entries.Count - 1);
            }
            return merge;
        }

        /// <summary>Puts the catalog back as it was before the merge.</summary>
        public void Undo()
        {
            if (!Changed) return;
            if (Added)
            {
                for (int i = Dropped.Count - 1; i >= 0; i--) catalog.Entries.Add(Dropped[i]);
                catalog.Entries.Remove(Entry);
                return;
            }
            Entry.Description = oldDescription;
            Entry.Notes = oldNotes;
            Entry.Tags = oldTags;
        }

        static bool Same(ScanDescription a, ScanDescription b)
        {
            return string.Equals(a.Name, b.Name, StringComparison.Ordinal)
                && string.Equals(a.Category, b.Category, StringComparison.Ordinal)
                && string.Equals(a.Summary, b.Summary, StringComparison.Ordinal)
                && Same(a.Details, b.Details);
        }

        static bool Same(List<string> a, List<string> b)
        {
            int count = a == null ? 0 : a.Count;
            if (count != (b == null ? 0 : b.Count)) return false;
            for (int i = 0; i < count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }
    }

    /// <summary>The catalog's folder: the index, catalog.json, and one picture per entry.</summary>
    public sealed class ScanCatalogStore
    {
        public const string IndexFile = "catalog.json";
        const string ImageExtension = ".jpg";

        readonly string directory;
        readonly Action<string> warn;

        /// <summary>Set when an index that must be kept could not be copied, so it is not overwritten.</summary>
        bool mustKeepIndex;

        /// <param name="warn">Told about each file that could not be read or written, for the log.</param>
        public ScanCatalogStore(string directory, Action<string> warn = null)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("A folder is needed.", nameof(directory));
            this.directory = directory;
            this.warn = warn;
        }

        string IndexPath { get { return Path.Combine(directory, IndexFile); } }

        /// <summary>Never null. An index that cannot be read is kept as catalog.bad.</summary>
        public ScanCatalog Load()
        {
            mustKeepIndex = false;
            ScanCatalog catalog;
            string error;
            if (!HudJson.TryReadFile(IndexPath, out catalog, out error))
            {
                if (ExistingIndex() != null)
                {
                    // The reason is left out: a JSON error can quote the value it tripped on, such as a note.
                    Warn("Could not read " + IndexFile + ".");
                    mustKeepIndex = !KeepIndex();
                }
                return new ScanCatalog();
            }
            if (catalog.Version > ScanCatalog.CurrentVersion)
            {
                // Saving would drop whatever the newer format added.
                Warn(IndexFile + " was saved by a newer version of the app.");
                mustKeepIndex = !KeepIndex();
            }
            catalog.Normalise();
            return catalog;
        }

        public bool Save(ScanCatalog catalog)
        {
            if (catalog == null) return false;
            if (mustKeepIndex)
            {
                if (!KeepIndex()) return false;
                mustKeepIndex = false;
            }
            if (HudJson.TryWriteFile(IndexPath, catalog)) return true;
            Warn("Could not save " + IndexFile + ".");
            return false;
        }

        /// <summary>
        /// Takes a scan from the PC into the catalog, without saving it. A known id gets only what the PC
        /// may edit (description, notes and tags). An unknown one is inserted in saved-date order, without
        /// a picture, and the cap then drops the oldest. Null if the scan has no usable id.
        /// <paramref name="incoming"/> is copied, not kept.
        /// </summary>
        public static ScanMerge Merge(ScanCatalog catalog, ScanEntry incoming)
        {
            if (catalog == null || incoming == null || !ProfileStore.IsSafeId(incoming.Id)) return null;
            if (catalog.Entries == null) catalog.Entries = new List<ScanEntry>();
            var clean = new ScanEntry
            {
                Id = incoming.Id,
                SavedUtcMs = incoming.SavedUtcMs,
                Label = LineText.Flat(incoming.Label, LinkLimits.MaxScanLabelLength),
                Confidence = incoming.Confidence,
                DistanceMetres = incoming.DistanceMetres,
                Description = Cleaned(incoming.Description),
                Notes = incoming.Notes,
                Tags = incoming.Tags
            };
            clean.CleanNotesAndTags();    // makes its own list of tags
            ScanEntry known = catalog.Find(clean.Id);
            return known != null ? ScanMerge.Update(catalog, known, clean) : ScanMerge.Insert(catalog, clean);
        }

        /// <summary>A trimmed and limited copy; an empty description for null.</summary>
        internal static ScanDescription Cleaned(ScanDescription from)
        {
            var copy = new ScanDescription();
            if (from != null)
            {
                copy.Name = from.Name;
                copy.Category = from.Category;
                copy.Summary = from.Summary;
                copy.Details = from.Details;
            }
            copy.Normalise();    // makes its own list of details
            return copy;
        }

        /// <summary>True if the bytes start as a JPEG does and are within the size the link allows.</summary>
        public static bool IsPicture(byte[] jpeg)
        {
            return jpeg != null && jpeg.Length >= 3 && jpeg.Length <= LinkProtocol.MaxPictureBytes
                && jpeg[0] == 0xFF && jpeg[1] == 0xD8 && jpeg[2] == 0xFF
                && JpegSize.Fits(jpeg, MaxPictureSide);
        }

        /// <summary>The longest side, in pixels, of a picture taken from the PC. Scan crops are far smaller.</summary>
        public const int MaxPictureSide = 2048;

        /// <summary>The entry's picture file, or null if there is none or it cannot be read.</summary>
        public byte[] ReadImage(ScanEntry entry)
        {
            string path = ImagePath(entry);
            if (path == null) return null;
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > LinkProtocol.MaxPictureBytes) return null;
                return File.ReadAllBytes(path);
            }
            catch (Exception e) when (IsFileError(e))
            {
                Warn("Could not read a picture: " + e.Message);
                return null;
            }
        }

        /// <summary>Writes &lt;id&gt;.jpg and returns that file name, or null if it could not be written.</summary>
        public string WriteImage(string id, byte[] jpeg)
        {
            // The id becomes a file name, so the same rule as for profile ids applies.
            if (!ProfileStore.IsSafeId(id) || jpeg == null || jpeg.Length == 0) return null;
            string name = id + ImageExtension;
            string path = Path.Combine(directory, name);
            string tmp = path + HudJson.TempSuffix;
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(tmp, jpeg);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return name;
            }
            catch (Exception e) when (IsFileError(e))
            {
                Warn("Could not save a picture: " + e.Message);
                Delete(tmp);
                return null;
            }
        }

        /// <summary>Where the entry's picture is, always inside the folder; null if it names none.</summary>
        public string ImagePath(ScanEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ImageFile) || entry.ImageFile.IndexOf('\0') >= 0)
                return null;
            string name = Path.GetFileName(entry.ImageFile);
            // Only pictures, so that a damaged entry cannot get the index deleted.
            if (!name.EndsWith(ImageExtension, StringComparison.OrdinalIgnoreCase)) return null;
            return Path.Combine(directory, name);
        }

        public void DeleteImage(ScanEntry entry)
        {
            string path = ImagePath(entry);
            if (path != null) Delete(path);
        }

        void Delete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) when (IsFileError(e)) { Warn("Could not delete a file: " + e.Message); }
        }

        /// <summary>The index, or what an interrupted first save left of it; null if there is neither.</summary>
        string ExistingIndex()
        {
            if (File.Exists(IndexPath)) return IndexPath;
            string tmp = IndexPath + HudJson.TempSuffix;
            return File.Exists(tmp) ? tmp : null;
        }

        bool KeepIndex()
        {
            try
            {
                string source = ExistingIndex();
                if (source == null) return true;
                File.Copy(source, Path.ChangeExtension(IndexPath, ".bad"), true);
                Warn("A copy of " + IndexFile + " was kept as catalog.bad.");
                return true;
            }
            catch (Exception e) when (IsFileError(e))
            {
                Warn("Could not copy " + IndexFile + ": " + e.Message);
                return false;
            }
        }

        static bool IsFileError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is ArgumentException
                || e is NotSupportedException;
        }

        void Warn(string message)
        {
            if (warn != null) warn(message);
        }
    }
}
