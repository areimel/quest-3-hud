using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>What the status of a picture download means.</summary>
    public enum PictureAnswer
    {
        /// <summary>The body is the answer: it is checked against what the scan's document promised.</summary>
        CheckBytes,
        /// <summary>The PC does not have it.</summary>
        Gone,
        /// <summary>Anything else says nothing about the picture, so it is still wanted.</summary>
        TryAgain
    }

    /// <summary>
    /// Which scan pictures still have to travel, one at a time (protocol 5.8). Uploads are what the PC
    /// asked for on this link; it asks again on the next. Downloads are remembered until they succeed or
    /// prove impossible, because a scan's document is not sent again just for its picture. A failed one is
    /// tried again a few times, after a pause that grows while nothing gets through.
    /// </summary>
    public sealed class PictureQueue
    {
        /// <summary>So that one picture that keeps failing cannot go round and round.</summary>
        public const int MaxAttemptsPerLink = 3;
        /// <summary>The pause after a first failure; it doubles with each further one.</summary>
        public const long FirstRetryDelayMs = 5000;
        public const long MaxRetryDelayMs = 60000;

        readonly Dictionary<string, int> failed = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> failedUploads = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, ScanPictureInfo> lacking;
        readonly Queue<string> uploads = new Queue<string>();
        readonly HashSet<string> pendingUploads = new HashSet<string>(StringComparer.Ordinal);
        readonly List<string> downloads = new List<string>();
        long pausedFrom, pausedUntil;
        int failuresInARow;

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

        /// <summary>Says whether a scan is in the catalog; uploads of others are dropped. Null takes all.</summary>
        public Predicate<string> IsKnown { get; set; }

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
            pendingUploads.Clear();
            downloads.Clear();
            failed.Clear();
            failedUploads.Clear();
            Resume();
        }

        /// <summary>The PC wants these. No more than a full catalog waits at once.</summary>
        public void Upload(IEnumerable<string> ids)
        {
            foreach (string id in ids)
            {
                if (!ProfileStore.IsSafeId(id) || (IsKnown != null && !IsKnown(id))) continue;
                int times;
                if (failedUploads.TryGetValue(id, out times) && times >= MaxAttemptsPerLink) continue;
                Enqueue(id);
            }
        }

        void Enqueue(string id)
        {
            if (pendingUploads.Count < ScanCatalog.MaxEntries && pendingUploads.Add(id)) uploads.Enqueue(id);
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
            id = null;
            if (!upload)
            {
                id = downloads[0];
                downloads.RemoveAt(0);
            }
            else if (uploads.Count > 0)
            {
                id = uploads.Dequeue();
                pendingUploads.Remove(id);
            }
            return id != null;
        }

        /// <summary>As above, but nothing while the pause after a failure lasts.</summary>
        public bool TryNext(long nowMs, out string id, out bool upload)
        {
            // A clock that went back before the failure ends the pause rather than stretching it.
            if (nowMs >= pausedFrom && nowMs < pausedUntil)
            {
                id = null;
                upload = false;
                return false;
            }
            return TryNext(out id, out upload);
        }

        public static PictureAnswer Judge(long status)
        {
            if (status == 200) return PictureAnswer.CheckBytes;
            return status == 404 ? PictureAnswer.Gone : PictureAnswer.TryAgain;
        }

        /// <summary>
        /// A download failed in a way that may pass: it goes to the back of the queue, a few times a link,
        /// and stays in <see cref="Lacking"/> for the next one.
        /// </summary>
        public void Retry(string id)
        {
            if (!lacking.ContainsKey(id)) return;
            int times;
            failed.TryGetValue(id, out times);
            failed[id] = ++times;
            if (times < MaxAttemptsPerLink && !downloads.Contains(id)) downloads.Add(id);
        }

        /// <summary><see cref="Retry(string)"/>, and a pause before anything else is tried.</summary>
        public void Retry(string id, long nowMs)
        {
            if (!lacking.ContainsKey(id)) return;
            Pause(nowMs);
            Retry(id);
        }

        /// <summary>
        /// An upload did not get through: it goes to the back of the queue after a pause, a few times a
        /// link.
        /// </summary>
        public void RetryUpload(string id, long nowMs)
        {
            Pause(nowMs);
            int times;
            failedUploads.TryGetValue(id, out times);
            failedUploads[id] = ++times;
            if (times < MaxAttemptsPerLink) Enqueue(id);
        }

        /// <summary>An upload arrived.</summary>
        public void Sent(string id)
        {
            failedUploads.Remove(id);
            Resume();
        }

        /// <summary>It arrived, or fetching it again would not help.</summary>
        public void Forget(string id)
        {
            if (lacking.Remove(id)) Unsaved = true;
            failed.Remove(id);
            Resume();
        }

        void Pause(long nowMs)
        {
            long delay = FirstRetryDelayMs;
            for (int i = 0; i < failuresInARow && delay < MaxRetryDelayMs; i++) delay *= 2;
            failuresInARow++;
            pausedFrom = nowMs;
            pausedUntil = nowMs + Math.Min(delay, MaxRetryDelayMs);
        }

        void Resume()
        {
            failuresInARow = 0;
            pausedFrom = pausedUntil = 0;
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
