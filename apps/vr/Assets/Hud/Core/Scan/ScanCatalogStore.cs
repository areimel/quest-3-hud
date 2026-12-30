using System;
using System.IO;

namespace Hud.Core
{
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
                    Warn("Could not read " + IndexFile + " (" + error + ").");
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
