using System;
using System.Collections.Generic;
using System.Text;

namespace Hud.Core
{
    /// <summary>What to do with an incoming document: apply it, ignore it, or answer <c>sync.reject</c>.</summary>
    public enum IncomingDecision { Apply, Ignore, Invalid }

    /// <summary>What the headset remembers about one document beside its content.</summary>
    public sealed class SyncEntry
    {
        public Revision Rev { get; set; }
        public bool Deleted { get; set; }

        /// <summary>Hash of the synced body in local time; empty for a tombstone.</summary>
        public string Hash { get; set; } = "";
    }

    /// <summary>
    /// The revision of every synced document, saved as <c>sync.json</c>. It finds local edits by
    /// comparing content hashes and decides what to apply and what to send (protocol sections 6 and 7).
    /// </summary>
    public sealed class SyncIndex
    {
        public const int CurrentVersion = 1;
        public const long TombstoneLifetimeMs = 90L * 24 * 60 * 60 * 1000;
        public const int MaxTombstones = 1000;

        public int Version { get; set; } = CurrentVersion;

        /// <summary>This installation's id, made once. Set by <see cref="Normalise"/>.</summary>
        public string DeviceId { get; set; } = "";

        /// <summary>Link time minus headset time, as last measured; 0 before the first measurement.</summary>
        public long ClockOffsetMs { get; set; }

        /// <summary>
        /// <see cref="ClockOffsetMs"/> has been measured on the link of the PC now paired; until then a
        /// phone's measurement sets it. Null in a file from before this was kept.
        /// </summary>
        public bool? PcMeasured { get; set; }

        /// <summary>By document id, ignoring case.</summary>
        public Dictionary<string, SyncEntry> Docs { get; set; } = NewDocs();

        static Dictionary<string, SyncEntry> NewDocs()
        {
            return new Dictionary<string, SyncEntry>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The hash stored for a synced body.</summary>
        public static string HashOf(string body)
        {
            return LinkProof.Hex(LinkProof.Sha256(Encoding.UTF8.GetBytes(body ?? "")));
        }

        /// <summary>Call after loading or creating. Drops what cannot be used and restores the id rules.</summary>
        public void Normalise()
        {
            Version = CurrentVersion;
            if (!LinkProof.IsDeviceId(DeviceId, LinkProof.HeadsetPrefix))
                DeviceId = LinkProof.NewDeviceId(LinkProof.HeadsetPrefix);
            var kept = NewDocs();
            if (Docs != null)
                foreach (var pair in Docs)
                {
                    SyncEntry entry = pair.Value;
                    if (!DocumentIds.IsValid(pair.Key) || entry == null || entry.Rev == null || !entry.Rev.IsValid) continue;
                    if (entry.Hash == null) entry.Hash = "";
                    SyncEntry other;
                    if (!kept.TryGetValue(pair.Key, out other) || Revision.Compare(entry.Rev, other.Rev) > 0)
                    {
                        kept.Remove(pair.Key);      // the newer entry's spelling too
                        kept[pair.Key] = entry;
                    }
                }
            Docs = kept;
        }

        /// <summary>The entry for an id, or null.</summary>
        public SyncEntry Find(string id)
        {
            SyncEntry entry;
            return Docs.TryGetValue(id, out entry) ? entry : null;
        }

        /// <summary>
        /// Call with the hash of a document that exists locally. If it is new, was deleted or has changed,
        /// stamps a new revision and returns true. Pass 0 for <paramref name="now"/> for an automatic change.
        /// </summary>
        public bool Observe(string id, string hash, long now, string device)
        {
            SyncEntry entry = Find(id);
            if (entry != null && !entry.Deleted && string.Equals(entry.Hash, hash, StringComparison.Ordinal)) return false;
            Store(id, Revision.Next(entry?.Rev, now, device), false, hash);
            return true;
        }

        /// <summary>
        /// Makes a tombstone. Only for a delete seen while the app runs, never for a document that is
        /// merely absent at startup. False when there is no live entry.
        /// </summary>
        public bool ObserveDelete(string id, long now, string device)
        {
            SyncEntry entry = Find(id);
            if (entry == null || entry.Deleted) return false;
            Store(id, Revision.Next(entry.Rev, now, device), true, "");
            return true;
        }

        /// <summary>
        /// Stores a revision as given: an incoming document after it was applied (with the hash of the
        /// state as read back), or a first entry such as <see cref="Revision.Untouched"/>.
        /// </summary>
        public void Accept(string id, Revision revision, bool deleted, string hash)
        {
            if (revision == null) throw new ArgumentNullException(nameof(revision));
            Store(id, new Revision(revision.T, revision.D), deleted, deleted ? "" : hash);
        }

        /// <summary>
        /// Gives a live local copy a revision that beats <paramref name="after"/>, so that it goes back to
        /// the sender: a refused delete, or content the headset had to repair.
        /// </summary>
        public Revision Restamp(string id, Revision after, long now, string device, string hash)
        {
            Revision stored = Find(id)?.Rev;
            Revision previous = Revision.Compare(stored, after) >= 0 ? stored : after;
            Revision next = Revision.Next(previous, now, device);
            Store(id, next, false, hash);
            return next;
        }

        void Store(string id, Revision revision, bool deleted, string hash)
        {
            // Ids ignore case, but the peer is sent the key: it takes the spelling of the newest document.
            Docs.Remove(id);
            Docs[id] = new SyncEntry { Rev = revision, Deleted = deleted, Hash = hash ?? "" };
        }

        /// <summary>
        /// Invalid for an id that does not parse and for a revision that is out of range, names no device
        /// or is too far ahead (<see cref="Revision.IsTooFarAhead"/>); otherwise Apply only when it is newer than what
        /// is held. Whether a tombstone may be carried out is <c>HudDocuments</c>' business.
        /// </summary>
        public IncomingDecision Classify(string id, Revision incoming, long linkNow)
        {
            if (!DocumentIds.IsValid(id) || incoming == null || !incoming.IsValid) return IncomingDecision.Invalid;
            if (!PeerKinds.IsDevice(incoming.D)) return IncomingDecision.Invalid;
            Revision held = Find(id)?.Rev;
            if (Revision.IsTooFarAhead(incoming, held, linkNow)) return IncomingDecision.Invalid;
            return Revision.Compare(incoming, held) > 0 ? IncomingDecision.Apply : IncomingDecision.Ignore;
        }

        /// <summary>True when <see cref="Classify"/> says to apply.</summary>
        public bool ShouldApply(string id, Revision incoming, long linkNow)
        {
            return Classify(id, incoming, linkNow) == IncomingDecision.Apply;
        }

        /// <summary>
        /// Every document and tombstone, for <c>sync.manifest</c>. Tombstones are cleaned up first.
        /// </summary>
        /// <param name="now">Link time.</param>
        /// <param name="includes">Which document ids to list; null for all.</param>
        public Dictionary<string, Revision> Manifest(long now, Predicate<string> includes = null)
        {
            PruneTombstones(now);
            var manifest = new Dictionary<string, Revision>(StringComparer.Ordinal);
            foreach (var pair in Docs)
                if (includes == null || includes(pair.Key)) manifest[pair.Key] = pair.Value.Rev;
            return manifest;
        }

        static Dictionary<string, Revision> IgnoringCase(IDictionary<string, Revision> manifest)
        {
            var copy = new Dictionary<string, Revision>(StringComparer.OrdinalIgnoreCase);
            if (manifest != null)
                foreach (var pair in manifest) copy[pair.Key] = pair.Value;
            return copy;
        }

        /// <summary>
        /// Replaces revisions that the peer would refuse as too far ahead, tombstones included, so that they
        /// can be sent (protocol 6.5). Call with the peer's manifest, before <see cref="Missing"/>.
        /// Returns how many were replaced. An id that <paramref name="includes"/> refuses is left alone: the
        /// peer's manifest says nothing of it, and lowering it could put it under the other peer's copy.
        /// </summary>
        public int RepairFuture(IDictionary<string, Revision> remoteManifest, long linkNow, string device,
            Predicate<string> includes = null)
        {
            Dictionary<string, Revision> remote = IgnoringCase(remoteManifest);
            int count = 0;
            foreach (var pair in Docs)
            {
                if (includes != null && !includes(pair.Key)) continue;
                Revision theirs;
                remote.TryGetValue(pair.Key, out theirs);
                Revision repaired = Revision.Repaired(pair.Value.Rev, theirs, linkNow, device);
                if (repaired == null) continue;
                pair.Value.Rev = repaired;
                count++;
            }
            return count;
        }

        /// <summary>The ids the peer lacks or has older, in sending order.</summary>
        public List<string> Missing(IDictionary<string, Revision> remoteManifest, Predicate<string> includes = null)
        {
            Dictionary<string, Revision> remote = IgnoringCase(remoteManifest);
            var ids = new List<string>();
            foreach (var pair in Docs)
            {
                if (includes != null && !includes(pair.Key)) continue;
                Revision theirs;
                remote.TryGetValue(pair.Key, out theirs);
                if (Revision.Compare(pair.Value.Rev, theirs) > 0) ids.Add(pair.Key);
            }
            ids.Sort((a, b) =>
            {
                int byDeleted = Docs[a].Deleted.CompareTo(Docs[b].Deleted);
                return byDeleted != 0 ? byDeleted : DocumentIds.Compare(a, b);
            });
            return ids;
        }

        /// <summary>
        /// At startup only: forgets live entries whose document is gone, so that the peer sends it again.
        /// </summary>
        public List<string> DropMissing(IEnumerable<string> presentIds)
        {
            var present = new HashSet<string>(presentIds, StringComparer.OrdinalIgnoreCase);
            var dropped = new List<string>();
            foreach (var pair in Docs)
                if (!pair.Value.Deleted && !present.Contains(pair.Key)) dropped.Add(pair.Key);
            foreach (string id in dropped) Docs.Remove(id);
            return dropped;
        }

        public static bool TombstoneExpired(long t, long now) { return now - t > TombstoneLifetimeMs; }

        /// <summary>Drops old tombstones, then the oldest beyond the limit. Returns how many went.</summary>
        public int PruneTombstones(long now)
        {
            var tombstones = new List<KeyValuePair<string, SyncEntry>>();
            foreach (var pair in Docs)
                if (pair.Value.Deleted) tombstones.Add(pair);
            tombstones.Sort((a, b) => Revision.Compare(b.Value.Rev, a.Value.Rev));    // newest first

            int removed = 0;
            for (int i = 0; i < tombstones.Count; i++)
            {
                if (i < MaxTombstones && !TombstoneExpired(tombstones[i].Value.Rev.T, now)) continue;
                Docs.Remove(tombstones[i].Key);
                removed++;
            }
            return removed;
        }
    }
}
