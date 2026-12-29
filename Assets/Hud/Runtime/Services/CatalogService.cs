using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The wearer's saved scans and their pictures. A scan saved while its description is still pending
    /// gets it when the answer arrives.
    /// </summary>
    public sealed class CatalogService : IHudService, IDisposable
    {
        const int MaxThumbnails = 8;

        readonly HudApp app;
        readonly ScanCatalogStore store;
        readonly ScanCatalog catalog;
        /// <summary>Loaded pictures by entry id, the least recently used first.</summary>
        readonly List<KeyValuePair<string, Texture2D>> thumbnails = new List<KeyValuePair<string, Texture2D>>();
        ScanResult awaiting;    // saved while pending; only one request is ever in flight
        string awaitingId;

        public CatalogService(HudApp app)
        {
            this.app = app;
            store = HudStorage.OpenScans();
            catalog = store.Load();
        }

        /// <summary>A saved entry got its description.</summary>
        public event Action Changed;

        /// <summary>Newest first.</summary>
        public IReadOnlyList<ScanEntry> Entries { get { return catalog.Entries; } }

        public ScanEntry Find(string id) { return catalog.Find(id); }

        public void Tick(HudTime now) { }

        /// <summary>Saves a copy of the scan; the picture may be null. False if the index was not written.</summary>
        public bool Save(ScanResult result, Texture2D picture)
        {
            if (result == null) return false;
            string id = Guid.NewGuid().ToString("N");
            var jpeg = ScanPicture.Encode(picture);
            string imageFile = jpeg == null ? null : store.WriteImage(id, jpeg);
            var dropped = catalog.Add(result, id, HudTime.Now.UtcMs, imageFile);

            if (!store.Save(catalog))
            {
                var entry = catalog.Remove(id);
                store.DeleteImage(entry);
                catalog.Entries.AddRange(dropped);
                return false;
            }
            foreach (var old in dropped)
            {
                store.DeleteImage(old);
                Evict(old.Id);
            }
            if (result.Status == DescribeStatus.Pending)
            {
                awaiting = result;
                awaitingId = id;
            }
            return true;
        }

        /// <summary>Completes the entry of a scan that was saved before its description came.</summary>
        public void DescriptionArrived(ScanResult result)
        {
            if (result == null || !ReferenceEquals(result, awaiting)) return;
            var entry = catalog.Find(awaitingId);
            awaiting = null;
            awaitingId = null;
            if (result.Status != DescribeStatus.Done || entry == null) return;

            entry.Description = result.Description;
            if (!store.Save(catalog)) Debug.LogWarning("[HUD] A scan's description was not saved.");
            Changed?.Invoke();
        }

        /// <summary>Removes the entry and its picture; false if there is none or it could not be saved.</summary>
        public bool Delete(string id)
        {
            var entry = catalog.Find(id);
            if (entry == null) return false;
            int index = catalog.Entries.IndexOf(entry);
            catalog.Remove(id);
            if (!store.Save(catalog))
            {
                catalog.Entries.Insert(index, entry);
                return false;
            }
            store.DeleteImage(entry);
            Evict(id);
            return true;
        }

        /// <summary>The entry's picture, or null. The service owns it and may destroy it later.</summary>
        public Texture2D Thumbnail(ScanEntry entry)
        {
            if (entry == null) return null;
            int at = IndexOfThumbnail(entry.Id);
            if (at >= 0)
            {
                var cached = thumbnails[at];
                thumbnails.RemoveAt(at);
                thumbnails.Add(cached);
                return cached.Value;
            }

            var texture = Load(store.ImagePath(entry));
            if (texture == null) return null;
            if (thumbnails.Count >= MaxThumbnails) Evict(thumbnails[0].Key);
            thumbnails.Add(new KeyValuePair<string, Texture2D>(entry.Id, texture));
            return texture;
        }

        public void Dispose()
        {
            foreach (var pair in thumbnails) UnityEngine.Object.Destroy(pair.Value);
            thumbnails.Clear();
            awaiting = null;
            awaitingId = null;
        }

        static Texture2D Load(string path)
        {
            if (path == null) return null;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (IOException e) { return Unreadable(e); }
            catch (UnauthorizedAccessException e) { return Unreadable(e); }

            var texture = new Texture2D(2, 2, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp };
            if (texture.LoadImage(bytes, true)) return texture;
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        static Texture2D Unreadable(Exception e)
        {
            Debug.LogWarning("[HUD] Could not read a scan's picture: " + e.Message);
            return null;
        }

        int IndexOfThumbnail(string id)
        {
            return thumbnails.FindIndex(pair => string.Equals(pair.Key, id, StringComparison.Ordinal));
        }

        void Evict(string id)
        {
            int at = IndexOfThumbnail(id);
            if (at < 0) return;
            UnityEngine.Object.Destroy(thumbnails[at].Value);
            thumbnails.RemoveAt(at);
        }
    }
}
