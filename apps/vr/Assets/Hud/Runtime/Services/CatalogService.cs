using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The wearer's saved scans and their pictures. A scan saved while its description is still pending
    /// gets it when the answer arrives. The paired PC edits and deletes scans through here too.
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
        SaveBatch batch;        // open while the PC's changes of one message are gathered

        public CatalogService(HudApp app)
        {
            this.app = app;
            store = HudStorage.OpenScans();
            catalog = store.Load();
        }

        /// <summary>The catalog or one of its pictures changed; raised once, after <see cref="EntryChanged"/>.</summary>
        public event Action Changed;

        /// <summary>
        /// One scan changed: its id, whether it is gone, and whether the change came from the PC, so that
        /// it is not sent back. A scan dropped by the cap is a local delete even when a scan from the PC
        /// pushed it out.
        /// </summary>
        public event Action<string, bool, bool> EntryChanged;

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
            if (result.Status == DescribeStatus.Pending)
            {
                awaiting = result;
                awaitingId = id;
            }
            EntryChanged?.Invoke(id, false, false);
            Forget(dropped);
            Changed?.Invoke();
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
            EntryChanged?.Invoke(entry.Id, false, false);
            Changed?.Invoke();
        }

        /// <summary>
        /// Until <see cref="EndBatch"/>, changes through <see cref="Apply"/> and
        /// <see cref="RemoveRemote"/> are made in memory only and reported later. Does nothing if a batch
        /// is open already.
        /// </summary>
        public void BeginBatch()
        {
            if (batch == null) batch = new SaveBatch();
        }

        /// <summary>
        /// Writes the index once for the whole batch, then raises the events, <see cref="Changed"/> once.
        /// False if it could not be saved; every change of the batch has been taken back then.
        /// </summary>
        public bool EndBatch()
        {
            SaveBatch ending = batch;
            batch = null;
            if (ending == null || ending.Count == 0) return true;
            if (!ending.Commit(() => store.Save(catalog))) return false;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Saves a change already made in memory, now or when the batch ends.</summary>
        bool Commit(Action undo, Action saved)
        {
            if (batch != null)
            {
                batch.Add(undo, saved);
                return true;
            }
            if (!store.Save(catalog))
            {
                undo();
                return false;
            }
            saved();
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Takes a scan from the PC: its description, notes and tags for a known id (the picture and the
        /// rest stay), or the whole of an unknown one, which the cap may drop again at once. False if the
        /// id is unusable or the index could not be saved; nothing has changed then.
        /// </summary>
        public bool Apply(ScanEntry incoming)
        {
            var merge = ScanCatalogStore.Merge(catalog, incoming);
            if (merge == null) return false;
            if (!merge.Changed) return true;
            return Commit(merge.Undo, () =>
            {
                string id = merge.Entry.Id;
                // The PC's description wins over an answer that is still on its way.
                if (merge.DescriptionChanged && string.Equals(id, awaitingId, StringComparison.Ordinal))
                {
                    awaiting = null;
                    awaitingId = null;
                }
                if (!merge.Dropped.Contains(merge.Entry)) EntryChanged?.Invoke(id, false, true);
                Forget(merge.Dropped);
            });
        }

        /// <summary>Removes the entry and its picture; false if there is none or it could not be saved.</summary>
        public bool Delete(string id)
        {
            return catalog.Find(id) != null && Remove(id, false);
        }

        /// <summary>A delete from the PC. True if the scan is gone, also when there was none.</summary>
        public bool RemoveRemote(string id)
        {
            return catalog.Find(id) == null || Remove(id, true);
        }

        bool Remove(string id, bool remote)
        {
            var entry = catalog.Find(id);
            int index = catalog.Entries.IndexOf(entry);
            catalog.Remove(id);
            return Commit(() => catalog.Entries.Insert(index, entry), () =>
            {
                store.DeleteImage(entry);
                Evict(id);
                EntryChanged?.Invoke(id, true, remote);
            });
        }

        /// <summary>The bytes of the scan's JPEG file, or null if there is none.</summary>
        public byte[] ReadPicture(string id)
        {
            return store.ReadImage(catalog.Find(id));
        }

        /// <summary>
        /// Gives a scan the picture fetched from the PC. False if there is no such scan, the bytes are
        /// not a JPEG within the size limit, or it could not be saved.
        /// </summary>
        public bool SetPicture(string id, byte[] jpeg)
        {
            var entry = catalog.Find(id);
            if (entry == null || !ScanCatalogStore.IsPicture(jpeg)) return false;
            string previous = entry.ImageFile;
            string name = store.WriteImage(id, jpeg);
            if (name == null) return false;

            entry.ImageFile = name;
            bool replaced = !string.Equals(previous, name, StringComparison.Ordinal);
            if (!store.Save(catalog))
            {
                // A file of the same name has been overwritten already, so it stays.
                if (replaced) store.DeleteImage(entry);
                entry.ImageFile = previous;
                Evict(id);
                return false;
            }
            if (replaced) store.DeleteImage(new ScanEntry { ImageFile = previous });
            Evict(id);
            EntryChanged?.Invoke(id, false, true);
            Changed?.Invoke();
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

        /// <summary>Entries the cap dropped: their pictures go, and they count as deleted here.</summary>
        void Forget(List<ScanEntry> dropped)
        {
            foreach (var old in dropped)
            {
                store.DeleteImage(old);
                Evict(old.Id);
                EntryChanged?.Invoke(old.Id, true, false);
            }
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
