using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>What came of one <c>sync.docs</c> message.</summary>
    public sealed class IncomingResult
    {
        public List<RejectedDocument> Rejected { get; } = new List<RejectedDocument>();

        /// <summary>
        /// Documents the headset had to change or keep, which go back, and on to the other peer, with a
        /// newer revision.
        /// </summary>
        public List<string> SendBack { get; } = new List<string>();

        /// <summary>
        /// Documents and tombstones whose revision was stored exactly as received, also one for a document
        /// that was never here.
        /// </summary>
        public List<string> Applied { get; } = new List<string>();

        /// <summary>By scan id: the pictures that are not on the headset, as the documents describe them.</summary>
        public Dictionary<string, ScanPictureInfo> MissingPictures { get; } = new Dictionary<string, ScanPictureInfo>();
    }

    /// <summary>
    /// Puts arriving documents in place (protocol 5.2, 6.4 and 7.4). After each, the state is read back
    /// and its hash stored with the revision as received, so nothing the headset normalises comes back
    /// as an edit.
    /// </summary>
    public sealed class LinkIncoming
    {
        readonly LinkEdits edits;
        readonly ILinkContent target;
        readonly ShippedProfiles shipped;
        IncomingResult result;
        long linkNow;
        /// <summary>Scan documents whose change is not on disk yet; a delete has no scan.</summary>
        readonly List<KeyValuePair<LinkDocument, IncomingScan>> unsaved =
            new List<KeyValuePair<LinkDocument, IncomingScan>>();
        /// <summary>Note lists in place whose names are not yet checked against each other.</summary>
        readonly List<(LinkDocument Doc, NoteList Wanted, NoteList Stored)> arrivedLists =
            new List<(LinkDocument Doc, NoteList Wanted, NoteList Stored)>();

        public LinkIncoming(LinkEdits edits, ILinkContent target, ShippedProfiles shipped)
        {
            this.edits = edits;
            this.target = target;
            this.shipped = shipped;
        }

        /// <summary>
        /// Applies one message. Local edits must have been taken (<see cref="LinkEdits.Take"/>) just before,
        /// or an arriving document could wipe one out unnoticed.
        /// </summary>
        public IncomingResult Apply(IEnumerable<LinkDocument> documents, long utcNowMs)
        {
            result = new IncomingResult();
            linkNow = edits.LinkTime(utcNowMs);
            unsaved.Clear();
            arrivedLists.Clear();
            bool saved;
            try
            {
                foreach (LinkDocument doc in HudDocuments.InApplyOrder(documents))
                {
                    if (doc.Kind == null) Reject(doc, RejectCodes.UnknownKind, "unknown document id");
                    else if (doc.Deleted) Delete(doc);
                    else Upsert(doc);
                }
                SettleNotes();
            }
            finally
            {
                saved = target.EndMessage();
            }
            // Only now may the index say that a scan's change has arrived.
            foreach (var scan in unsaved) SettleScan(scan.Key, scan.Value, saved);
            edits.TimerSeen();
            edits.Unsaved = true;
            return result;
        }

        void Upsert(LinkDocument doc)
        {
            HudContent held = target.Content;
            string part = DocumentIds.PartOf(doc.Id);
            switch (doc.Kind)
            {
                case DocumentIds.ProfileKind:
                    var ids = new List<string>();
                    Profile existing = null;
                    foreach (Profile p in held.Profiles)
                    {
                        ids.Add(p.Id);
                        if (string.Equals(p.Id, part, StringComparison.OrdinalIgnoreCase)) existing = p;
                    }
                    var profile = HudDocuments.ReadProfile(doc.Id, doc.Body, existing, ids);
                    if (IsWanted(doc, profile))
                        Settle(doc, shipped.Matches(profile.Value)
                            ? target.ResetProfile(profile.Value.Id) : target.SaveProfile(profile.Value));
                    break;

                case DocumentIds.NotesKind:
                    var notes = HudDocuments.ReadNotes(doc.Id, doc.Body);
                    if (!IsWanted(doc, notes)) break;
                    NoteList applied = target.ApplyNotes(notes.Value);
                    if (applied != null) arrivedLists.Add((doc, notes.Value, applied));
                    else Settle(doc, false);
                    break;

                case DocumentIds.Timer:
                    var timer = HudDocuments.ReadTimer(doc.Id, doc.Body, held.State.Timer, edits.Index.ClockOffsetMs);
                    if (!IsWanted(doc, timer)) break;
                    target.ApplyTimer(timer.Value);
                    Settle(doc, true);
                    break;

                case DocumentIds.Weather:
                    var weather = HudDocuments.ReadWeather(doc.Id, doc.Body);
                    if (!IsWanted(doc, weather)) break;
                    target.ApplyWeather(weather.Value);
                    Settle(doc, true);
                    break;

                case DocumentIds.Prefs:
                    var prefs = HudDocuments.ReadPrefs(doc.Id, doc.Body);
                    if (!IsWanted(doc, prefs)) break;
                    if (target.ApplyPrefs(prefs.Value)) Settle(doc, true);
                    else SendBack(doc);     // the peer names a profile that is not here
                    break;

                case DocumentIds.ScanKind:
                    var scan = HudDocuments.ReadScan(doc.Id, doc.Body, FindScan(held, part));
                    if (!IsWanted(doc, scan)) break;
                    if (target.ApplyScan(scan.Value.Entry))
                        unsaved.Add(new KeyValuePair<LinkDocument, IncomingScan>(doc, scan.Value));
                    else Settle(doc, false);
                    break;
            }
        }

        /// <summary>
        /// Names are checked once, against what the whole message leaves: one document may free the name
        /// another takes, by a rename or a delete.
        /// </summary>
        void SettleNotes()
        {
            if (arrivedLists.Count == 0) return;
            var stored = new List<NoteList>(arrivedLists.Count);
            foreach (var list in arrivedLists) stored.Add(list.Stored);
            target.Content.State.Notes.MakeNamesUnique(stored);
            foreach (var list in arrivedLists)
            {
                if (HudDocuments.WasRenamed(list.Wanted, list.Stored)) SendBack(list.Doc);
                else Settle(list.Doc, true);
            }
        }

        void SettleScan(LinkDocument doc, IncomingScan scan, bool saved)
        {
            if (!saved)
            {
                Reject(doc, RejectCodes.StorageFailed, doc.Deleted ? "could not be deleted" : "could not be saved");
                return;
            }
            if (doc.Deleted)
            {
                Accept(doc, true, "");
                return;
            }
            ScanEntry kept = FindScan(target.Content, scan.Entry.Id);
            if (kept == null)
            {
                // Older than everything in a full catalog: a delete like any other the cap makes.
                edits.Index.Accept(doc.Id, doc.Rev, false, "");
                edits.Index.ObserveDelete(doc.Id, linkNow, edits.Index.DeviceId);
                result.SendBack.Add(doc.Id);
                return;
            }
            Settle(doc, true);
            if (scan.Picture != null && string.IsNullOrEmpty(kept.ImageFile))
                result.MissingPictures[kept.Id] = scan.Picture;
        }

        void Delete(LinkDocument doc)
        {
            string code = HudDocuments.CheckDelete(doc.Id);
            if (code != null)
            {
                Reject(doc, code, "cannot be deleted");
                return;
            }
            if (!IsNewer(doc)) return;

            string part = DocumentIds.PartOf(doc.Id);
            SyncEntry entry = edits.Index.Find(doc.Id);
            // An untouched shipped profile is no document (5.3), so there is nothing to delete or send back.
            if (entry == null && doc.Kind == DocumentIds.ProfileKind && shipped.IsShipped(part)) return;
            if (HudDocuments.RefusesDelete(doc.Id, target.Content, shipped))
            {
                SendBack(doc);
                return;
            }

            // One that was never here is remembered all the same, so that an older edit cannot bring it back.
            bool gone = true;
            if (entry != null && !entry.Deleted)
            {
                switch (doc.Kind)
                {
                    case DocumentIds.ProfileKind: gone = target.DeleteProfile(part); break;
                    case DocumentIds.NotesKind: gone = target.DeleteNotes(part); break;
                    default:
                        gone = target.DeleteScan(part);
                        if (!gone) break;
                        unsaved.Add(new KeyValuePair<LinkDocument, IncomingScan>(doc, null));
                        return;
                }
            }
            if (gone) Accept(doc, true, "");
            else Reject(doc, RejectCodes.StorageFailed, "could not be deleted");
        }

        static ScanEntry FindScan(HudContent content, string id)
        {
            foreach (ScanEntry entry in content.Scans)
                if (entry != null && string.Equals(entry.Id, id, StringComparison.Ordinal)) return entry;
            return null;
        }

        /// <summary>Validation comes first, then the revision (protocol 7.4).</summary>
        bool IsWanted<T>(LinkDocument doc, DocumentRead<T> read) where T : class
        {
            if (read.Ok) return IsNewer(doc);
            Reject(doc, read.Code, read.Message);
            return false;
        }

        bool IsNewer(LinkDocument doc)
        {
            IncomingDecision decision = edits.Index.Classify(doc.Id, doc.Rev, linkNow);
            if (decision == IncomingDecision.Invalid) Reject(doc, RejectCodes.Invalid, "rev: not usable");
            return decision == IncomingDecision.Apply;
        }

        void Settle(LinkDocument doc, bool stored)
        {
            string hash = stored ? edits.HashOf(doc.Id) : null;
            if (hash == null) Reject(doc, RejectCodes.StorageFailed, "could not be saved");
            else Accept(doc, false, hash);
        }

        /// <summary>The document is settled as it came.</summary>
        void Accept(LinkDocument doc, bool deleted, string hash)
        {
            edits.Index.Accept(doc.Id, doc.Rev, deleted, hash);
            result.Applied.Add(doc.Id);
        }

        /// <summary>The headset's copy wins: it gets a revision after the sender's and is sent.</summary>
        void SendBack(LinkDocument doc)
        {
            string hash = edits.HashOf(doc.Id);
            if (hash == null) return;
            edits.Index.Restamp(doc.Id, doc.Rev, linkNow, edits.Index.DeviceId, hash);
            result.SendBack.Add(doc.Id);
        }

        void Reject(LinkDocument doc, string code, string message)
        {
            result.Rejected.Add(new RejectedDocument { Id = doc.Id, Rev = doc.Rev, Code = code, Message = message });
        }
    }
}
