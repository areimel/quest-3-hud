using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// Keeps the headset's content and one peer's the same over whatever link is up (protocol sections 7
    /// and 12). What the links share is in <see cref="LinkHub"/>: local edits get their revisions there,
    /// link or no link, and the next manifest tells the peer about them.
    /// </summary>
    public sealed class LinkSync
    {
        readonly LinkHub hub;
        readonly ILinkContent content;
        readonly Action<string> log;

        Func<LinkMessage, bool> send;
        LinkOutbox outbox;          // null without a link
        HashSet<string> kinds;      // what the peer serves; null for all
        bool gotManifest, answering, sentDone, gotDone, restart;
        int sentBefore;

        /// <param name="log">Given document ids, codes and counts only.</param>
        internal LinkSync(LinkHub hub, PeerKind peer, ILinkContent content, Action<string> log)
        {
            this.hub = hub;
            Peer = peer;
            this.content = content;
            this.log = log;
        }

        public PeerKind Peer { get; }

        /// <summary>There is a link, whether or not the first exchange is over.</summary>
        public bool IsUp { get { return outbox != null; } }

        /// <summary>This peer's clock minus the headset's, whether or not it is the one link time follows.</summary>
        public long OffsetMs { get; private set; }

        /// <summary>Why <see cref="Tick"/> said that the link must be closed.</summary>
        public string FailCode { get { return restart ? LinkErrors.Internal : LinkErrors.Timeout; } }

        /// <summary>When both sides last agreed, by the headset's clock; 0 if not since the app started.</summary>
        public long LastSyncUtcMs { get; private set; }

        /// <summary>The first exchange on this link is complete in both directions.</summary>
        public bool IsLive { get { return sentDone && gotDone; } }

        /// <summary>The PC asks for the pictures of these scans.</summary>
        public event Action<List<string>> PicturesWanted;
        /// <summary>A scan arrived whose picture is not here: its id and what the picture must be.</summary>
        public event Action<string, ScanPictureInfo> PictureMissing;

        /// <summary>Whether this peer keeps a copy of the document's kind.</summary>
        public bool Serves(string documentId)
        {
            return kinds == null || kinds.Contains(DocumentIds.KindOf(documentId));
        }

        /// <summary>A link is up and its clock measured: sends the manifest.</summary>
        /// <param name="docKinds">From <c>welcome</c>; null when absent.</param>
        public void Start(Func<LinkMessage, bool> sendMessage, long offsetMs, long utcMs,
            IEnumerable<string> docKinds = null)
        {
            Stop();
            send = sendMessage;
            OffsetMs = offsetMs;
            kinds = PeerKinds.Served(Peer, docKinds);
            hub.Begin(this, utcMs);
            outbox = new LinkOutbox(send, log, PeerKinds.NameOf(Peer));
            LinkEdits edits = hub.Edits;
            send(new ManifestMessage { Docs = edits.Index.Manifest(edits.LinkTime(utcMs), Serves) });
        }

        /// <summary>The peer's clock has been measured again.</summary>
        public void SetOffset(long offsetMs)
        {
            OffsetMs = offsetMs;
            hub.OffsetMeasured(this);
        }

        /// <summary>
        /// The pairing has ended or gone to another peer: nothing agreed with the one before counts. Not
        /// for a lost link, which is <see cref="Stop"/>.
        /// </summary>
        public void PairingGone()
        {
            LastSyncUtcMs = 0;
            hub.PairingGone(Peer);
        }

        /// <summary>The link is gone.</summary>
        public void Stop()
        {
            outbox = null;
            send = null;
            gotManifest = answering = sentDone = gotDone = restart = false;
        }

        /// <summary>
        /// False when the link must be closed with <see cref="FailCode"/>: the peer has not acknowledged in
        /// time (7.4), or the manifests must be compared again.
        /// </summary>
        /// <param name="nowMs">A clock that never goes back.</param>
        public bool Tick(long nowMs, long utcMs)
        {
            if (outbox == null) return true;
            if (restart) return false;

            if (!outbox.Empty)
            {
                // A body goes out under the revision in the index, so the two must match.
                hub.TakeEdits(utcMs);
                HudContent now = content.Content;
                now.PictureOf = content.PictureOf;
                outbox.Pump(hub.Edits.Index, now, nowMs);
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

        /// <summary>Any message after the handshake. Those that are not about syncing are ignored.</summary>
        public void Receive(LinkMessage message, long utcMs)
        {
            if (outbox == null) return;
            switch (message)
            {
                case ManifestMessage manifest:
                    if (gotManifest) return;
                    gotManifest = true;
                    hub.TakeEdits(utcMs);
                    hub.Repair(this, manifest.Docs, utcMs);
                    sentBefore = outbox.SentCount;
                    outbox.AddEach(hub.Edits.Index.Missing(manifest.Docs, Serves));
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
                    if (Peer == PeerKind.Pc) PicturesWanted?.Invoke(want.Ids);
                    break;
            }
        }

        /// <summary>Queues together those of the documents that this peer serves; nothing without a link.</summary>
        internal void Add(List<string> ids)
        {
            if (outbox != null) outbox.AddTogether(ids.FindAll(Serves));
        }

        /// <summary>Takes the documents off the queue, if they wait there.</summary>
        internal void Unqueue(List<string> ids)
        {
            outbox?.Remove(ids);
        }

        /// <summary>Has the next <see cref="Tick"/> give the link up, so that it starts again.</summary>
        internal void Restart()
        {
            if (IsUp) restart = true;
        }

        void ReceiveDocs(DocsMessage docs, long utcMs)
        {
            hub.TakeEdits(utcMs);
            var served = new List<LinkDocument>();
            var unserved = new List<RejectedDocument>();
            foreach (LinkDocument doc in docs.Docs)
            {
                // An id of no known kind is left to the applying, which refuses it too.
                if (doc.Kind == null || Serves(doc.Id)) served.Add(doc);
                else unserved.Add(new RejectedDocument
                    { Id = doc.Id, Rev = doc.Rev, Code = RejectCodes.UnknownKind, Message = "kind not served" });
            }

            IncomingResult result = hub.Apply(this, served, utcMs);
            result.Rejected.AddRange(unserved);
            foreach (RejectedDocument doc in result.Rejected)
                log("Refused " + (DocumentIds.IsValid(doc.Id) ? doc.Id : "a document") + " (" + doc.Code + ")");
            if (result.Rejected.Count > 0) send(new RejectMessage { Seq = docs.Seq, Docs = result.Rejected });
            send(new AckMessage { Seq = docs.Seq });
            foreach (var picture in result.MissingPictures) PictureMissing?.Invoke(picture.Key, picture.Value);
            NoteProgress(utcMs);
        }

        void NoteProgress(long utcMs)
        {
            if (IsLive && outbox.Empty && outbox.Settled) LastSyncUtcMs = utcMs;
        }
    }
}
