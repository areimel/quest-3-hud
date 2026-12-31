using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// What the links share: the wearer's edits, the one clock offset, and the applying of documents.
    /// An edit made here goes to every linked peer, and a document from one peer goes on to the other
    /// with its revision unchanged, since the peers never talk to each other. One link's own part is
    /// <see cref="LinkSync"/>.
    /// </summary>
    public sealed class LinkHub
    {
        /// <summary>One gesture often saves several things, so edits wait a moment for each other.</summary>
        const long GatherMs = 300;

        readonly ILinkContent content;
        readonly LinkIncoming incoming;
        readonly LinkSync[] peers;
        PeerKind authority = PeerKind.Pc;
        bool gathering;
        long gatherUntilMs;
        /// <summary>The clock offset the timer's times last went out under, or would have.</summary>
        long timerOffsetMs;

        /// <param name="log">Given document ids, codes and counts only.</param>
        public LinkHub(LinkEdits edits, ILinkContent content, ShippedProfiles shipped, Action<string> log)
        {
            Edits = edits;
            this.content = content;
            incoming = new LinkIncoming(edits, content, shipped);
            timerOffsetMs = edits.Index.ClockOffsetMs;
            Pc = new LinkSync(this, PeerKind.Pc, content, log);
            Phone = new LinkSync(this, PeerKind.Phone, content, log);
            peers = new[] { Pc, Phone };
        }

        public LinkEdits Edits { get; }
        public LinkSync Pc { get; }
        public LinkSync Phone { get; }
        public LinkSync Of(PeerKind kind) { return kind == PeerKind.Phone ? Phone : Pc; }

        /// <summary>Link time or whose clock it is has changed, so a phone must be told soon.</summary>
        public event Action LinkTimeMoved;

        /// <summary>
        /// Whose clock link time is now. Only that peer's measurements move the stored offset. The PC's
        /// counts once it has been measured on the PC's link; until then, and without a PC, the phone's.
        /// </summary>
        public PeerKind ClockSource
        {
            get { return authority == PeerKind.Pc && Edits.Index.PcMeasured == true ? PeerKind.Pc : PeerKind.Phone; }
        }

        /// <summary>Which peer is to set link time: the PC while one is paired, linked or not.</summary>
        public PeerKind Authority
        {
            get { return authority; }
            set
            {
                if (value == authority) return;
                authority = value;
                if (value == PeerKind.Phone) Edits.Index.PcMeasured = false;
                if (Of(value).IsUp) OffsetMeasured(Of(value));
                LinkTimeMoved?.Invoke();
            }
        }

        /// <summary>A link is starting. It has no outbox yet, as its manifest covers what is taken here.</summary>
        internal void Begin(LinkSync peer, long utcMs)
        {
            bool first = !Edits.Built;
            long before = Edits.Index.ClockOffsetMs;
            NoteMeasured(peer);
            if (peer.Peer == ClockSource) Edits.Index.ClockOffsetMs = peer.OffsetMs;
            Edits.Build(utcMs);
            TakeEdits(utcMs);
            if (first) timerOffsetMs = Edits.Index.ClockOffsetMs;    // the first revisions are made under this one
            else if (MoveTimer()) Queue(new List<string> { DocumentIds.Timer }, null);
            Edits.Unsaved = true;
            TellIfMoved(before);
        }

        internal void OffsetMeasured(LinkSync peer)
        {
            NoteMeasured(peer);
            if (peer.Peer == ClockSource) AdoptOffset(peer.OffsetMs);
        }

        void NoteMeasured(LinkSync peer)
        {
            if (peer.Peer != PeerKind.Pc || authority != PeerKind.Pc || Edits.Index.PcMeasured == true) return;
            Edits.Index.PcMeasured = true;
            LinkTimeMoved?.Invoke();    // a phone is told link time from now on, also if it has not moved
        }

        /// <summary>
        /// A pairing has ended or gone to another peer. A PC's measurement goes with it, and a linked phone
        /// sets link time until a PC is measured again.
        /// </summary>
        internal void PairingGone(PeerKind kind)
        {
            if (kind != PeerKind.Pc || Edits.Index.PcMeasured != true) return;
            Edits.Index.PcMeasured = false;
            Edits.Unsaved = Edits.Built;
            if (Phone.IsUp) AdoptOffset(Phone.OffsetMs);
            LinkTimeMoved?.Invoke();
        }

        void AdoptOffset(long offsetMs)
        {
            long before = Edits.Index.ClockOffsetMs;
            Edits.Index.ClockOffsetMs = offsetMs;
            Edits.Unsaved = Edits.Built;
            if (MoveTimer()) Queue(new List<string> { DocumentIds.Timer }, null);
            TellIfMoved(before);
        }

        void TellIfMoved(long beforeMs)
        {
            if (Math.Abs(Edits.Index.ClockOffsetMs - beforeMs) > LinkClock.ToleranceMs) LinkTimeMoved?.Invoke();
        }

        /// <summary>
        /// The timer's times go out in link time but are hashed in the headset's, so a moved offset is not
        /// seen as an edit and the peers would keep them in the old one. Restamps a timer that is counting
        /// or has an alert, as an automatic change: an edit made on a peer meanwhile still wins.
        /// </summary>
        bool MoveTimer()
        {
            long offsetMs = Edits.Index.ClockOffsetMs;
            if (Math.Abs(offsetMs - timerOffsetMs) <= TimerEdits.AlertJitterMs) return false;
            timerOffsetMs = offsetMs;
            if (!Edits.Built || !TimerEdits.HoldsTime(content.Content.State.Timer)) return false;
            SyncEntry entry = Edits.Index.Find(DocumentIds.Timer);
            if (entry == null || entry.Deleted) return false;
            // The stored hash is kept, so that an edit still waiting is found as one.
            Edits.Index.Restamp(DocumentIds.Timer, null, 0, Edits.Index.DeviceId, entry.Hash);
            Edits.Unsaved = true;
            return true;
        }

        /// <summary>Takes waiting local edits once they have had a moment to gather.</summary>
        /// <param name="nowMs">A clock that never goes back.</param>
        public void Tick(long nowMs, long utcMs)
        {
            if (!Edits.Pending) return;
            if (!gathering)
            {
                gathering = true;
                gatherUntilMs = nowMs + GatherMs;
            }
            else if (nowMs >= gatherUntilMs) TakeEdits(utcMs);
        }

        /// <summary>Gives waiting local edits their revisions now, for example before the app is paused.</summary>
        public void TakeEdits(long utcMs)
        {
            gathering = false;
            List<string> changed = Edits.Take(utcMs);
            if (changed.Contains(DocumentIds.Timer)) timerOffsetMs = Edits.Index.ClockOffsetMs;
            if (changed.Count > 0) Queue(changed, null);
        }

        /// <summary>
        /// Puts a peer's documents in place. What the headset answers with goes to both; what it applied
        /// as received goes on to the other one.
        /// </summary>
        internal IncomingResult Apply(LinkSync from, List<LinkDocument> documents, long utcMs)
        {
            IncomingResult result = incoming.Apply(documents, utcMs);
            // Its newer revision replaced ours, so what still waits for it would only send its own back.
            from.Unqueue(result.Applied);
            from.Add(result.SendBack);
            var onward = new List<string>(result.Applied);
            onward.AddRange(result.SendBack);
            if (onward.Count > 0) Queue(onward, from);
            return result;
        }

        /// <summary>
        /// Replaces revisions of ours that this peer would refuse, told by its manifest. The other peer may
        /// hold the future revision that was just replaced and would ignore the lower one, so queueing is
        /// not enough: reconnecting compares manifests again, and that peer then repairs its own copy.
        /// </summary>
        internal void Repair(LinkSync peer, Dictionary<string, Revision> manifest, long utcMs)
        {
            if (Edits.Index.RepairFuture(manifest, Edits.LinkTime(utcMs), Edits.Index.DeviceId, peer.Serves) == 0)
                return;
            Edits.Unsaved = true;
            foreach (LinkSync other in peers)
                if (other != peer) other.Restart();
        }

        /// <summary>
        /// A scan's picture has been stored. The document stays the revision it was; its hash is read again.
        /// </summary>
        public void PictureStored(string scanId, long utcMs)
        {
            TakeEdits(utcMs);
            string id = DocumentIds.Scan(scanId);
            SyncEntry entry = Edits.Index.Find(id);
            string hash = Edits.HashOf(id);
            if (entry == null || entry.Deleted || hash == null) return;
            Edits.Index.Accept(id, entry.Rev, false, hash);
            Edits.Unsaved = true;
        }

        void Queue(List<string> ids, LinkSync except)
        {
            foreach (LinkSync peer in peers)
                if (peer != except) peer.Add(ids);
        }
    }
}
