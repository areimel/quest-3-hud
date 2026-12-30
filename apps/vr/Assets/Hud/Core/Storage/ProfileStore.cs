using System;
using System.Collections.Generic;
using System.IO;

namespace Hud.Core
{
    /// <summary>
    /// Shipped profiles plus the wearer's own. Shipped ones are never modified: the first change
    /// writes a user copy with the same id, which then takes its place until it is reset.
    /// </summary>
    public sealed class ProfileStore
    {
        readonly Dictionary<string, string> defaultJson = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> defaultOrder = new List<string>();
        readonly Dictionary<string, Profile> profiles = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> order = new List<string>();
        readonly string userDir;
        readonly List<string> errors = new List<string>();
        readonly Action<string> report;

        /// <param name="defaults">JSON text of each shipped profile, in display order.</param>
        /// <param name="userDir">Folder for the wearer's copies; null keeps everything in memory (tests).</param>
        /// <param name="report">Told about each file that could not be read, for the log.</param>
        public ProfileStore(IEnumerable<string> defaults, string userDir, Action<string> report = null)
        {
            this.userDir = userDir;
            this.report = report;
            foreach (string json in defaults)
            {
                Profile p;
                string error;
                if (!HudJson.TryRead(json, out p, out error) || string.IsNullOrEmpty(p.Id))
                {
                    Report("Skipped a shipped profile: " + (error ?? "it has no id."));
                    continue;
                }
                p.Normalise();
                defaultJson[p.Id] = json;
                defaultOrder.Add(p.Id);
                Add(p);
            }
            LoadUserCopies();
            if (order.Count == 0) Add(new Profile { Id = "default", Name = "Default" });
        }

        /// <summary>A profile was saved, reset or deleted, whoever did it.</summary>
        public event Action Changed;

        public IReadOnlyList<string> Ids { get { return order; } }

        /// <summary>What could not be read while loading. Those files are left where they are.</summary>
        public IReadOnlyList<string> Errors { get { return errors; } }

        public Profile Get(string id)
        {
            Profile p;
            if (id != null && profiles.TryGetValue(id, out p)) return p;
            return profiles[order[0]];
        }

        public bool IsShipped(string id) { return id != null && defaultJson.ContainsKey(id); }

        /// <summary>The id after <paramref name="id"/> in display order, wrapping round.</summary>
        public string Next(string id)
        {
            int i = IndexOf(id);
            return order[(i + 1) % order.Count];
        }

        /// <summary>False if the profile could not be written; it is still updated in memory.</summary>
        public bool Save(Profile p)
        {
            if (p == null || !IsSafeId(p.Id)) return false;
            p.Normalise();
            Add(p);
            bool written = userDir == null || (KeepOriginal(PathFor(p.Id)) && HudJson.TryWriteFile(PathFor(p.Id), p));
            Changed?.Invoke();
            return written;
        }

        /// <summary>Restores a shipped profile's original arrangement. False for wearer-made profiles.</summary>
        public bool Reset(string id)
        {
            string json;
            Profile p;
            if (id == null || !defaultJson.TryGetValue(id, out json) || !HudJson.TryRead(json, out p)) return false;
            p.Normalise();
            profiles[p.Id] = p;
            DeleteFile(p.Id);
            Changed?.Invoke();
            return true;
        }

        public Profile Duplicate(string id, string newName)
        {
            Profile copy;
            if (!HudJson.TryRead(HudJson.Write(Get(id)), out copy)) return null;
            copy.Name = string.IsNullOrWhiteSpace(newName) ? Get(id).Name + " copy" : newName.Trim();
            copy.Id = UniqueId(copy.Name);
            if (Save(copy)) return copy;
            // Not on disk, so it must not stay in the list either.
            profiles.Remove(copy.Id);
            order.Remove(copy.Id);
            Changed?.Invoke();
            return null;
        }

        public bool Rename(string id, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName) || id == null || !profiles.ContainsKey(id)) return false;
            Profile p = profiles[id];
            p.Name = newName.Trim();
            return Save(p);
        }

        /// <summary>Deletes a wearer-made profile. Shipped ones can only be reset; the last one stays.</summary>
        public bool Delete(string id)
        {
            if (id == null || !profiles.ContainsKey(id) || IsShipped(id) || order.Count <= 1) return false;
            string key = profiles[id].Id;
            profiles.Remove(key);
            order.RemoveAll(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
            DeleteFile(key);
            Changed?.Invoke();
            return true;
        }

        void Add(Profile p)
        {
            if (!profiles.ContainsKey(p.Id)) order.Add(p.Id);
            profiles[p.Id] = p;
        }

        int IndexOf(string id)
        {
            for (int i = 0; i < order.Count; i++)
                if (string.Equals(order[i], id, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        string UniqueId(string name)
        {
            var chars = new System.Text.StringBuilder();
            foreach (char c in name.ToLowerInvariant())
                chars.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ? c : '-');
            string stem = chars.ToString().Trim('-');
            if (stem.Length == 0) stem = "profile";
            if (stem.Length > 32) stem = stem.Substring(0, 32);
            string id = stem;
            for (int n = 2; profiles.ContainsKey(id); n++) id = stem + "-" + n;
            return id;
        }

        string PathFor(string id) { return Path.Combine(userDir, id + ".json"); }

        /// <summary>An id becomes a file name, so it may only hold letters, digits, '-' and '_'.</summary>
        public static bool IsSafeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '-' && c != '_')
                    return false;
            return true;
        }

        void Report(string message)
        {
            errors.Add(message);
            if (report != null) report(message);
        }

        /// <summary>
        /// Copies a file that is about to be replaced or removed, if doing so would lose something:
        /// a version 1 file to ".v1.bak", one from a newer app to ".v3.bak" (its own number), an
        /// unreadable one to ".bad". Each is written only once.
        /// False if the copy was needed and failed, so the original must be left alone.
        /// </summary>
        static bool KeepOriginal(string path)
        {
            try
            {
                if (!File.Exists(path)) return true;
                Profile old;
                string suffix;
                if (!HudJson.TryReadFile(path, out old)) suffix = ".bad";
                else if (old.Slots != null || old.Version < Profile.CurrentVersion) suffix = ".v1.bak";
                else if (old.Version > Profile.CurrentVersion) suffix = ".v" + old.Version + ".bak";
                else return true;
                string backup = Path.ChangeExtension(path, suffix);
                if (!File.Exists(backup)) File.Copy(path, backup);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void DeleteFile(string id)
        {
            if (userDir == null) return;
            string path = PathFor(id);
            if (!KeepOriginal(path)) return;
            try
            {
                // The temporary file first, or an interrupted delete could bring the profile back.
                if (File.Exists(path + HudJson.TempSuffix)) File.Delete(path + HudJson.TempSuffix);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void LoadUserCopies()
        {
            if (userDir == null || !Directory.Exists(userDir)) return;
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (string file in Directory.GetFiles(userDir, "*.json")) paths.Add(file);
                // A save interrupted before its first rename leaves only the temporary file.
                foreach (string file in Directory.GetFiles(userDir, "*.json" + HudJson.TempSuffix))
                    paths.Add(file.Substring(0, file.Length - HudJson.TempSuffix.Length));
            }
            catch (IOException e) { Report("Could not list saved profiles: " + e.Message); }
            catch (UnauthorizedAccessException e) { Report("Could not list saved profiles: " + e.Message); }
            foreach (string path in paths)
            {
                Profile p;
                string error;
                if (!HudJson.TryReadFile(path, out p, out error) || !IsSafeId(p.Id))
                {
                    Report("Skipped " + Path.GetFileName(path) + ": " + (error ?? "it has no usable id."));
                    continue;
                }
                if (p.Version > Profile.CurrentVersion)
                {
                    // Reading it here would drop whatever the newer format added.
                    Report("Skipped " + Path.GetFileName(path) + ": it was saved by a newer version of the app.");
                    continue;
                }
                p.Normalise();
                Add(p);
            }
        }
    }
}
