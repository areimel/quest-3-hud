using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>What was found where the revision index is kept.</summary>
    public enum StoredIndex
    {
        /// <summary>There has never been one: this headset has not synced yet.</summary>
        Missing,
        Unreadable,
        Read
    }

    /// <summary>
    /// Finds the wearer's edits by comparing the content with the hashes in the <see cref="SyncIndex"/>,
    /// and gives each a revision (protocol sections 6 and 7.7). Whoever changes content only marks what
    /// kind changed; <see cref="Take"/> does the comparing.
    /// </summary>
    public sealed class LinkEdits
    {
        /// <summary>
        /// The link time given to a change found at startup, so that <see cref="Revision.Next"/> yields
        /// the smallest revision that beats the one it was based on.
        /// </summary>
        const long AtStartup = 1;

        readonly ShippedProfiles shipped;
        readonly Func<HudContent> content;
        readonly HashSet<string> markedScans = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool stateMarked, profilesMarked;
        TimerState timerSeen;

        /// <param name="index">Normalised already. Used and changed from here on.</param>
        /// <param name="stateLost">The file with notes, timer and preferences was missing or unreadable.</param>
        public LinkEdits(SyncIndex index, StoredIndex stored, bool stateLost, ShippedProfiles shipped,
            Func<HudContent> content)
        {
            Index = index;
            this.shipped = shipped;
            this.content = content;
            if (stored == StoredIndex.Missing) return;      // see Build

            HudContent now = content();
            List<string> ids = HudDocuments.Enumerate(now, shipped, index);
            // Absent without a delete seen while running means lost, so a peer sends it again.
            index.DropMissing(ids);
            foreach (string id in ids)
            {
                string hash = Hash(id, now);
                if (hash == null) continue;
                if (stored == StoredIndex.Unreadable || (stateLost && IsInState(id)))
                    index.Accept(id, Revision.Untouched(index.DeviceId), false, hash);
                // The index is saved after the content, so a mismatch may be a peer's edit that arrived
                // just before the app was killed. Stamped as made now, it would beat a later one there.
                else index.Observe(id, hash, AtStartup, index.DeviceId);
            }
            Finish(now);
        }

        public SyncIndex Index { get; }

        /// <summary>False until the first link; nothing has a revision before that.</summary>
        public bool Built { get; private set; }

        /// <summary>The index differs from the file. Whoever saves it clears this.</summary>
        public bool Unsaved { get; set; }

        /// <summary>A delete was recorded that the file may not hold yet. Whoever saves it clears this.</summary>
        public bool TombstoneUnsaved { get; set; }

        /// <summary>Something was marked since the last <see cref="Take"/>.</summary>
        public bool Pending { get { return stateMarked || profilesMarked || markedScans.Count > 0; } }

        /// <summary>Link time now, which revisions are made in: the PC's clock, or a phone's without a PC.</summary>
        public long LinkTime(long utcNowMs) { return utcNowMs + Index.ClockOffsetMs; }

        /// <summary>Notes, timer, weather or preferences may have changed.</summary>
        public void MarkState() { stateMarked = true; }

        public void MarkProfiles() { profilesMarked = true; }

        public void MarkScan(string id) { markedScans.Add(id); }

        /// <summary>
        /// The first revisions of a headset that has been in use: content as shipped loses to any edit,
        /// the wearer's own counts as edited now (protocol 6.3). Call once the clock is measured.
        /// </summary>
        public void Build(long utcNowMs)
        {
            if (Built) return;
            HudContent now = content();
            foreach (string id in HudDocuments.Enumerate(now, shipped, Index))
            {
                JObject body = HudDocuments.Write(id, now, 0);
                if (body == null) continue;
                if (HudDocuments.IsDefault(id, body, shipped))
                    Index.Accept(id, Revision.Untouched(Index.DeviceId), false, HudDocuments.Hash(body));
                else Index.Observe(id, HudDocuments.Hash(body), LinkTime(utcNowMs), Index.DeviceId);
            }
            Finish(now);
        }

        void Finish(HudContent now)
        {
            Built = true;
            Unsaved = true;
            timerSeen = TimerEdits.Copy(now.State.Timer);
            ClearMarks();
        }

        void ClearMarks()
        {
            stateMarked = profilesMarked = false;
            markedScans.Clear();
        }

        /// <summary>Gives a revision to every marked document that changed or went, and returns their ids.</summary>
        public List<string> Take(long utcNowMs)
        {
            var changed = new List<string>();
            if (!Built || !Pending) return changed;

            HudContent now = content();
            long linkNow = LinkTime(utcNowMs);
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in HudDocuments.Enumerate(now, shipped, Index))
            {
                present.Add(id);
                if (!IsMarked(id)) continue;
                string hash = Hash(id, now);
                bool automatic = id == DocumentIds.Timer && TimerEdits.IsAutomatic(timerSeen, now.State.Timer, utcNowMs);
                if (hash != null && Index.Observe(id, hash, automatic ? 0 : linkNow, Index.DeviceId)) changed.Add(id);
            }

            var gone = new List<string>();
            foreach (var pair in Index.Docs)
                if (!pair.Value.Deleted && IsMarked(pair.Key) && !present.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (string id in gone)
                if (Index.ObserveDelete(id, linkNow, Index.DeviceId))
                {
                    changed.Add(id);
                    TombstoneUnsaved = true;
                }

            if (stateMarked) TimerSeen();
            ClearMarks();
            if (changed.Count > 0) Unsaved = true;
            return changed;
        }

        /// <summary>Later automatic changes of the timer are told from its present state.</summary>
        public void TimerSeen() { timerSeen = TimerEdits.Copy(content().State.Timer); }

        /// <summary>The hash of a document as it is stored now; null if there is none.</summary>
        public string HashOf(string id) { return Hash(id, content()); }

        static string Hash(string id, HudContent now)
        {
            JObject body = HudDocuments.Write(id, now, 0);
            return body == null ? null : HudDocuments.Hash(body);
        }

        bool IsMarked(string id)
        {
            switch (DocumentIds.KindOf(id))
            {
                case DocumentIds.ProfileKind: return profilesMarked;
                case DocumentIds.ScanKind: return markedScans.Contains(DocumentIds.PartOf(id));
                default: return stateMarked;
            }
        }

        static bool IsInState(string id)
        {
            string kind = DocumentIds.KindOf(id);
            return kind != DocumentIds.ProfileKind && kind != DocumentIds.ScanKind;
        }
    }
}
