using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// The documents waiting to go to a peer on one link: size limits, numbering, acknowledgements and
    /// what the peer refused (protocol 7.3 to 7.5). Bodies are made when they are sent, a few at a time,
    /// so that a first sync does not hold up a frame.
    /// </summary>
    public sealed class LinkOutbox
    {
        /// <summary>Documents that belong together may go over this.</summary>
        const int DocumentsPerPump = 10;

        readonly Func<LinkMessage, bool> send;
        readonly Action<string> log;
        readonly string peerName;
        readonly List<List<string>> groups = new List<List<string>>();
        readonly Dictionary<int, long> unacknowledged = new Dictionary<int, long>();    // seq, sent at
        readonly Dictionary<string, Revision> refused = new Dictionary<string, Revision>(StringComparer.OrdinalIgnoreCase);
        int seq;

        /// <param name="peerName">What the log calls the other side.</param>
        public LinkOutbox(Func<LinkMessage, bool> send, Action<string> log, string peerName = "PC")
        {
            this.send = send;
            this.log = log;
            this.peerName = peerName;
        }

        /// <summary>Nothing is waiting to be sent.</summary>
        public bool Empty { get { return groups.Count == 0; } }

        /// <summary>Everything sent has been acknowledged.</summary>
        public bool Settled { get { return unacknowledged.Count == 0; } }

        /// <summary>How many documents went out so far.</summary>
        public int SentCount { get; private set; }

        /// <summary>Queues documents that should arrive in one message.</summary>
        public void AddTogether(List<string> ids)
        {
            for (int from = 0; from < ids.Count; from += LinkProtocol.MaxDocumentsPerMessage)
                groups.Add(ids.GetRange(from, Math.Min(LinkProtocol.MaxDocumentsPerMessage, ids.Count - from)));
        }

        /// <summary>Queues documents that have nothing to do with each other.</summary>
        public void AddEach(IEnumerable<string> ids)
        {
            foreach (string id in ids) groups.Add(new List<string> { id });
        }

        /// <summary>Forgets that these documents wait to be sent. What went out stays unacknowledged.</summary>
        public void Remove(List<string> ids)
        {
            var gone = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            foreach (List<string> group in groups) group.RemoveAll(gone.Contains);
            groups.RemoveAll(group => group.Count == 0);
        }

        /// <summary>Sends one message, if anything is waiting.</summary>
        /// <param name="content">With <see cref="HudContent.PictureOf"/> set.</param>
        /// <param name="nowMs">A clock that never goes back.</param>
        public void Pump(SyncIndex index, HudContent content, long nowMs)
        {
            var docs = new List<LinkDocument>();
            // A message may hold an id once, and a document can be queued again while it waits.
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int bytes = 0;
            while (groups.Count > 0)
            {
                List<string> group = groups[0];
                if (docs.Count > 0 && docs.Count + group.Count > DocumentsPerPump) break;

                int size;
                List<LinkDocument> made = Make(group, index, content, out size);
                if (docs.Count > 0 && bytes + size > LinkProtocol.BatchTargetBytes) break;
                groups.RemoveAt(0);
                if (group.Count > 1 && size > LinkProtocol.MaxMessageBytes / 2)
                {
                    // Too much for one message, so they go one by one after all.
                    for (int i = 0; i < group.Count; i++) groups.Insert(i, new List<string> { group[i] });
                    continue;
                }
                foreach (LinkDocument doc in made)
                    if (included.Add(doc.Id)) docs.Add(doc);
                bytes += size;
            }
            if (docs.Count == 0) return;

            docs.Sort((a, b) =>
            {
                int byDeleted = a.Deleted.CompareTo(b.Deleted);
                return byDeleted != 0 ? byDeleted : DocumentIds.Compare(a.Id, b.Id);
            });
            if (!send(new DocsMessage { Seq = ++seq, Docs = docs })) return;    // the link is ending
            unacknowledged[seq] = nowMs;
            SentCount += docs.Count;
        }

        List<LinkDocument> Make(List<string> ids, SyncIndex index, HudContent content, out int size)
        {
            var made = new List<LinkDocument>();
            size = 0;
            foreach (string id in ids)
            {
                SyncEntry entry = index.Find(id);
                Revision no;
                if (entry == null || (refused.TryGetValue(id, out no) && no.Equals(entry.Rev))) continue;
                if (entry.Deleted)
                {
                    made.Add(new LinkDocument { Id = id, Rev = entry.Rev, Deleted = true });
                    continue;
                }

                JObject body = HudDocuments.Write(id, content, index.ClockOffsetMs);
                if (body == null) continue;     // gone a moment ago; its tombstone follows
                if (LacksItsPicture(id, body, content))
                {
                    // Sent without it, the PC would never get the picture. The next manifest offers it again.
                    log("Picture unreadable, held back: " + id);
                    continue;
                }
                int length = LinkWire.BodyBytes(body);
                if (length > LinkProtocol.MaxDocumentBytes)
                {
                    refused[id] = entry.Rev;
                    log("Too large to sync: " + id);
                    continue;
                }
                // The id in the body is the one to go by: the index may know it in another case.
                string part = (string)body["id"];
                string wireId = part == null ? id : DocumentIds.KindOf(id) + "/" + part;
                made.Add(new LinkDocument { Id = wireId, Rev = entry.Rev, Body = body });
                size += length;
            }
            return made;
        }

        /// <summary>A scan that has a picture file, of which the body says nothing as it cannot be read.</summary>
        static bool LacksItsPicture(string id, JObject body, HudContent content)
        {
            if (content.PictureOf == null || DocumentIds.KindOf(id) != DocumentIds.ScanKind || body["picture"] is JObject)
                return false;
            string part = DocumentIds.PartOf(id);
            foreach (ScanEntry entry in content.Scans)
                if (entry != null && string.Equals(entry.Id, part, StringComparison.OrdinalIgnoreCase))
                    return !string.IsNullOrEmpty(entry.ImageFile);
            return false;
        }

        public void Acknowledge(int acknowledged) { unacknowledged.Remove(acknowledged); }

        /// <summary>These revisions are not sent again on this link.</summary>
        public void Refuse(RejectMessage message)
        {
            foreach (RejectedDocument doc in message.Docs)
            {
                if (!DocumentIds.IsValid(doc.Id)) continue;
                refused[doc.Id] = doc.Rev;
                log("The " + peerName + " refused " + doc.Id + " (" + KnownCode(doc.Code) + ")");
            }
        }

        /// <summary>The peer words the code, so only a known one is logged.</summary>
        static string KnownCode(string code)
        {
            switch (code)
            {
                case RejectCodes.Invalid:
                case RejectCodes.Limit:
                case RejectCodes.IdMismatch:
                case RejectCodes.Conflict:
                case RejectCodes.UnknownKind:
                case RejectCodes.TooLarge:
                case RejectCodes.StorageFailed: return code;
                default: return "unknown code";
            }
        }

        /// <summary>True when the peer has left a message unacknowledged for too long.</summary>
        public bool IsOverdue(long nowMs)
        {
            foreach (var pair in unacknowledged)
                if (nowMs - pair.Value >= LinkProtocol.AckTimeoutMs) return true;
            return false;
        }
    }
}
