using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// The documents waiting to go to the PC on one link: size limits, numbering, acknowledgements and
    /// what the PC refused (protocol 7.3 to 7.5). Bodies are made when they are sent, a few at a time,
    /// so that a first sync does not hold up a frame.
    /// </summary>
    public sealed class LinkOutbox
    {
        /// <summary>Documents that belong together may go over this.</summary>
        const int DocumentsPerPump = 10;

        readonly Func<LinkMessage, bool> send;
        readonly Action<string> log;
        readonly List<List<string>> groups = new List<List<string>>();
        readonly Dictionary<int, long> unacknowledged = new Dictionary<int, long>();    // seq, sent at
        readonly Dictionary<string, Revision> refused = new Dictionary<string, Revision>(StringComparer.OrdinalIgnoreCase);
        int seq;

        public LinkOutbox(Func<LinkMessage, bool> send, Action<string> log)
        {
            this.send = send;
            this.log = log;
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

        /// <summary>Sends one message, if anything is waiting.</summary>
        /// <param name="content">With <see cref="HudContent.PictureOf"/> set.</param>
        /// <param name="nowMs">A clock that never goes back.</param>
        public void Pump(SyncIndex index, HudContent content, long nowMs)
        {
            var docs = new List<LinkDocument>();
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
                docs.AddRange(made);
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
                int length = Encoding.UTF8.GetByteCount(body.ToString(Formatting.None));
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

        public void Acknowledge(int acknowledged) { unacknowledged.Remove(acknowledged); }

        /// <summary>These revisions are not sent again on this link.</summary>
        public void Refuse(RejectMessage message)
        {
            foreach (RejectedDocument doc in message.Docs)
            {
                if (!DocumentIds.IsValid(doc.Id)) continue;
                refused[doc.Id] = doc.Rev;
                log("The PC refused " + doc.Id + " (" + KnownCode(doc.Code) + ")");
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

        /// <summary>True when the PC has left a message unacknowledged for too long.</summary>
        public bool IsOverdue(long nowMs)
        {
            foreach (var pair in unacknowledged)
                if (nowMs - pair.Value >= LinkProtocol.AckTimeoutMs) return true;
            return false;
        }
    }
}
