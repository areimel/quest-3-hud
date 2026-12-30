using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// Which scan pictures still have to travel, one at a time (protocol 5.8). Uploads are what the PC
    /// asked for on this link; it asks again on the next. Downloads are remembered until they succeed or
    /// prove impossible, because a scan's document is not sent again just for its picture.
    /// </summary>
    public sealed class PictureQueue
    {
        readonly Dictionary<string, ScanPictureInfo> lacking;
        readonly List<string> uploads = new List<string>();
        readonly List<string> downloads = new List<string>();

        /// <param name="lacking">As saved in an earlier run; null for none.</param>
        public PictureQueue(Dictionary<string, ScanPictureInfo> lacking = null)
        {
            this.lacking = new Dictionary<string, ScanPictureInfo>(StringComparer.Ordinal);
            if (lacking == null) return;
            foreach (var pair in lacking)
                if (ProfileStore.IsSafeId(pair.Key) && pair.Value != null) this.lacking[pair.Key] = pair.Value;
        }

        /// <summary>To save: what is not on the headset yet, by scan id.</summary>
        public Dictionary<string, ScanPictureInfo> Lacking { get { return lacking; } }

        /// <summary><see cref="Lacking"/> differs from the file. Whoever saves it clears this.</summary>
        public bool Unsaved { get; set; }

        /// <summary>A new link: everything still lacking is tried once more.</summary>
        public void LinkUp()
        {
            LinkDown();
            downloads.AddRange(lacking.Keys);
        }

        public void LinkDown()
        {
            uploads.Clear();
            downloads.Clear();
        }

        /// <summary>The PC wants these.</summary>
        public void Upload(IEnumerable<string> ids)
        {
            foreach (string id in ids)
                if (!uploads.Contains(id)) uploads.Add(id);
        }

        public void Download(string id, ScanPictureInfo info)
        {
            if (info == null || !ProfileStore.IsSafeId(id)) return;
            lacking[id] = info;
            Unsaved = true;
            if (!downloads.Contains(id)) downloads.Add(id);
        }

        /// <summary>The next one to send or fetch, which leaves the queue. Downloads go first.</summary>
        public bool TryNext(out string id, out bool upload)
        {
            upload = downloads.Count == 0;
            List<string> from = upload ? uploads : downloads;
            id = null;
            if (from.Count == 0) return false;
            id = from[0];
            from.RemoveAt(0);
            return true;
        }

        /// <summary>It arrived, or fetching it again would not help.</summary>
        public void Forget(string id)
        {
            if (lacking.Remove(id)) Unsaved = true;
        }

        /// <summary>True only for exactly the bytes the scan's document promised.</summary>
        public bool IsExpected(string id, byte[] jpeg)
        {
            ScanPictureInfo info;
            return jpeg != null && lacking.TryGetValue(id, out info) && jpeg.Length == info.Bytes
                && string.Equals(LinkProof.Hex(LinkProof.Sha256(jpeg)), info.Sha256, StringComparison.Ordinal);
        }
    }
}
