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

        /// <param name="defaults">JSON text of each shipped profile, in display order.</param>
        /// <param name="userDir">Folder for the wearer's copies; null keeps everything in memory (tests).</param>
        public ProfileStore(IEnumerable<string> defaults, string userDir)
        {
            this.userDir = userDir;
            foreach (string json in defaults)
            {
                Profile p;
                if (!HudJson.TryRead(json, out p) || string.IsNullOrEmpty(p.Id)) continue;
                p.Normalise();
                defaultJson[p.Id] = json;
                defaultOrder.Add(p.Id);
                Add(p);
            }
            LoadUserCopies();
            if (order.Count == 0) Add(new Profile { Id = "default", Name = "Default" });
        }

        public IReadOnlyList<string> Ids { get { return order; } }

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

        public bool Save(Profile p)
        {
            if (p == null || string.IsNullOrEmpty(p.Id)) return false;
            p.Normalise();
            Add(p);
            return userDir == null || HudJson.TryWriteFile(PathFor(p.Id), p);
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
            return true;
        }

        public Profile Duplicate(string id, string newName)
        {
            Profile copy;
            if (!HudJson.TryRead(HudJson.Write(Get(id)), out copy)) return null;
            copy.Name = string.IsNullOrWhiteSpace(newName) ? Get(id).Name + " copy" : newName.Trim();
            copy.Id = UniqueId(copy.Name);
            return Save(copy) ? copy : null;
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

        void DeleteFile(string id)
        {
            if (userDir == null) return;
            try { if (File.Exists(PathFor(id))) File.Delete(PathFor(id)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void LoadUserCopies()
        {
            if (userDir == null || !Directory.Exists(userDir)) return;
            string[] files;
            try { files = Directory.GetFiles(userDir, "*.json"); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                Profile p;
                if (!HudJson.TryReadFile(file, out p) || string.IsNullOrEmpty(p.Id)) continue;
                p.Normalise();
                Add(p);
            }
        }
    }
}
