using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// Keeps the headset's content and the PC's the same over whatever link is up (protocol section 7).
    /// It outlives links: without one it goes on giving local edits their revisions, and the next
    /// manifest tells the PC about them.
    /// </summary>
    public sealed class LinkSync
    {
        /// <summary>One gesture often saves several things, so edits wait a moment for each other.</summary>
        const long GatherMs = 300;

        readonly LinkEdits edits;
        readonly ILinkContent content;
        readonly Action<string> log;
        readonly LinkIncoming incoming;

        Func<LinkMessage, bool> send;
        LinkOutbox outbox;      // null without a link
        bool gotManifest, answering, sentDone, gotDone, gathering;
        int sentBefore;
        long gatherUntilMs;
        /// <summary>The clock offset the timer's times last went out under, or would have.</summary>
        long timerOffsetMs;

        /// <param name="log">Given document ids, codes and counts only.</param>
        public LinkSync(LinkEdits edits, ILinkContent content, ShippedProfiles shipped, Action<string> log)
        {
            this.edits = edits;
            this.content = content;
            this.log = log;
            incoming = new LinkIncoming(edits, content, shipped);
            timerOffsetMs = edits.Index.ClockOffsetMs;
        }

        /// <summary>When both sides last agreed, by the headset's clock; 0 if not since the app started.</summary>
        public long LastSyncUtcMs { get; private set; }

        /// <summary>The first exchange on this link is complete in both directions.</summary>
        public bool IsLive { get { return sentDone && gotDone; } }

        /// <summary>The PC asks for the pictures of these scans.</summary>
        public event Action<List<string>> PicturesWanted;
        /// <summary>A scan arrived whose picture is not here: its id and what the picture must be.</summary>
        public event Action<string, ScanPictureInfo> PictureMissing;

        /// <summary>A link is up and its clock measured: sends the manifest.</summary>
        public void Start(Func<LinkMessage, bool> sendMessage, long offsetMs, long utcMs)
        {
            Stop();
            send = sendMessage;
            bool first = !edits.Built;
            edits.Index.ClockOffsetMs = offsetMs;
            edits.Build(utcMs);
            TakeEdits(utcMs);       // before the outbox exists, as the manifest covers them
            if (first) timerOffsetMs = offsetMs;    // the first revisions are made under this one
            else MoveTimer(offsetMs);
            outbox = new LinkOutbox(send, log);
            send(new ManifestMessage { Docs = edits.Index.Manifest(edits.LinkTime(utcMs)) });
            edits.Unsaved = true;
        }

        public void SetOffset(long offsetMs)
        {
            edits.Index.ClockOffsetMs = offsetMs;
            edits.Unsaved = edits.Built;
            if (MoveTimer(offsetMs) && outbox != null) outbox.AddTogether(new List<string> { DocumentIds.Timer });
        }

        /// <summary>
        /// The timer's times go out in the PC's clock but are hashed in the headset's, so a moved offset
        /// is not seen as an edit and the PC would keep them in the old one. Restamps a timer that is
        /// counting or has an alert, as an automatic change: an edit made on the PC meanwhile still wins.
        /// </summary>
        bool MoveTimer(long offsetMs)
        {
            if (Math.Abs(offsetMs - timerOffsetMs) <= TimerEdits.AlertJitterMs) return false;
            timerOffsetMs = offsetMs;
            if (!edits.Built || !TimerEdits.HoldsTime(content.Content.State.Timer)) return false;
            SyncEntry entry = edits.Index.Find(DocumentIds.Timer);
            if (entry == null || entry.Deleted) return false;
            // The stored hash is kept, so that an edit still waiting is found as one.
            edits.Index.Restamp(DocumentIds.Timer, null, 0, edits.Index.DeviceId, entry.Hash);
            edits.Unsaved = true;
            return true;
        }

        /// <summary>The link is gone.</summary>
        public void Stop()
        {
            outbox = null;
            send = null;
            gotManifest = answering = sentDone = gotDone = false;
        }

        /// <summary>False when the PC has not acknowledged in time, so the link must be closed (7.4).</summary>
        /// <param name="nowMs">A clock that never goes back.</param>
        public bool Tick(long nowMs, long utcMs)
        {
            if (edits.Pending)
            {
                if (!gathering)
                {
                    gathering = true;
                    gatherUntilMs = nowMs + GatherMs;
                }
                else if (nowMs >= gatherUntilMs) TakeEdits(utcMs);
            }
            if (outbox == null) return true;

            if (!outbox.Empty)
            {
                // A body goes out under the revision in the index, so the two must match.
                TakeEdits(utcMs);
                HudContent now = content.Content;
                now.PictureOf = content.PictureOf;
                outbox.Pump(edits.Index, now, nowMs);
            }
            if (answering && outbox.Empty)
            {
                answering = false;
                sentDone = true;
                send(new DoneMessage { Count = outbox.SentCount - sentBefore });
                NoteProgress(utcMs);
            }
            return !outbox.IsOverdue(nowMs);
        }

        /// <summary>Gives waiting local edits their revisions now, for example before the app is paused.</summary>
        public void TakeEdits(long utcMs)
        {
            gathering = false;
            List<string> changed = edits.Take(utcMs);
            if (changed.Contains(DocumentIds.Timer)) timerOffsetMs = edits.Index.ClockOffsetMs;
            if (outbox != null && changed.Count > 0) outbox.AddTogether(changed);
        }

        /// <summary>Any message after the handshake. Those that are not about syncing are ignored.</summary>
        public void Receive(LinkMessage message, long utcMs)
        {
            if (outbox == null) return;
            switch (message)
            {
                case ManifestMessage manifest:
                    if (gotManifest) return;
                    gotManifest = true;
                    TakeEdits(utcMs);
                    if (edits.Index.RepairFuture(manifest.Docs, edits.LinkTime(utcMs), edits.Index.DeviceId) > 0)
                        edits.Unsaved = true;
                    sentBefore = outbox.SentCount;
                    outbox.AddEach(edits.Index.Missing(manifest.Docs));
                    answering = true;       // Tick sends them, then sync.done
                    break;
                case DocsMessage docs:
                    ReceiveDocs(docs, utcMs);
                    break;
                case DoneMessage _:
                    gotDone = true;
                    NoteProgress(utcMs);
                    break;
                case AckMessage ack:
                    outbox.Acknowledge(ack.Seq);
                    NoteProgress(utcMs);
                    break;
                case RejectMessage reject:
                    outbox.Refuse(reject);
                    break;
                case PicturesWantMessage want:
                    PicturesWanted?.Invoke(want.Ids);
                    break;
            }
        }

        void ReceiveDocs(DocsMessage docs, long utcMs)
        {
            TakeEdits(utcMs);
            IncomingResult result = incoming.Apply(docs.Docs, utcMs);
            foreach (RejectedDocument doc in result.Rejected)
                log("Refused " + (DocumentIds.IsValid(doc.Id) ? doc.Id : "a document") + " (" + doc.Code + ")");
            if (result.Rejected.Count > 0) send(new RejectMessage { Seq = docs.Seq, Docs = result.Rejected });
            send(new AckMessage { Seq = docs.Seq });
            outbox.AddTogether(result.SendBack);
            foreach (var picture in result.MissingPictures) PictureMissing?.Invoke(picture.Key, picture.Value);
            NoteProgress(utcMs);
        }

        /// <summary>
        /// A scan's picture has been stored. The document stays the revision it was; its hash is read again.
        /// </summary>
        public void PictureStored(string scanId, long utcMs)
        {
            TakeEdits(utcMs);
            string id = DocumentIds.Scan(scanId);
            SyncEntry entry = edits.Index.Find(id);
            string hash = edits.HashOf(id);
            if (entry == null || entry.Deleted || hash == null) return;
            edits.Index.Accept(id, entry.Rev, false, hash);
            edits.Unsaved = true;
        }

        void NoteProgress(long utcMs)
        {
            if (IsLive && outbox.Empty && outbox.Settled) LastSyncUtcMs = utcMs;
        }
    }
}
