using System;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// One PC or phone: what a settings page needs of it, and what joins its
    /// <see cref="LinkConnection"/> to its <see cref="LinkSync"/>. All of it runs on the main thread.
    /// </summary>
    public class LinkPeer
    {
        readonly LinkConnection connection;
        readonly LinkSync sync;
        bool up, dropped, shownSynced;
        LinkStatus shownState;
        string shownReason, shownName;

        internal LinkPeer(PeerKind kind, LinkConnection connection, LinkSync sync)
        {
            Kind = kind;
            this.connection = connection;
            this.sync = sync;
            connection.Up += LinkUp;
            connection.Down += LinkDown;
            connection.PairingGone += sync.PairingGone;
            connection.ClockMoved += () => sync.SetOffset(connection.OffsetMs);
            connection.Received += Receive;
        }

        public PeerKind Kind { get; }

        // ---- For the settings pages and pair mode

        /// <summary>
        /// <see cref="State"/>, <see cref="Reason"/>, <see cref="Name"/> or whether there has been a sync
        /// changed. Raised from the service's tick, and not for every <see cref="LastSyncUtcMs"/>, which
        /// moves with every edit.
        /// </summary>
        public event Action Changed;

        /// <summary>The link is up and its clock measured.</summary>
        public event Action Connected;

        /// <summary>
        /// Once for each link that was <see cref="Connected"/>, also when the app is paused; not when it
        /// ends.
        /// </summary>
        public event Action Disconnected;

        public LinkStatus State { get { return connection.State; } }

        /// <summary>Why it is out of reach, as a sentence for the wearer; null when it is not.</summary>
        public string Reason { get { return connection.Reason; } }

        /// <summary>The paired PC's or phone's name, or null when not paired.</summary>
        public string Name { get { return connection.PcName; } }

        /// <summary>When both sides last agreed, by the headset's clock; 0 if not since the app started.</summary>
        public long LastSyncUtcMs { get { return sync.LastSyncUtcMs; } }

        /// <summary>
        /// The link runs over the plain TCP socket because the platform's failed. Only telling while
        /// <see cref="LinkStatus.Connected"/>: until something answers, the two take turns.
        /// </summary>
        public bool UsesFallbackSocket { get { return connection.UsesFallbackSocket; } }

        /// <summary>
        /// How the newest pairing attempt stands, by either route. Failed without a message before the
        /// first one and after <see cref="Abort"/>.
        /// </summary>
        public PairStatus Status() { return connection.Attempt; }

        /// <summary>
        /// Pairs with what shows this text as a QR code. Success replaces the one of this kind paired
        /// before, and for a PC the Scan server set before; failure goes back to it. A code of the other
        /// kind is refused.
        /// </summary>
        public void Pair(string qrText)
        {
            PairingPayload payload;
            switch (PairingPayload.TryParseUri(qrText, out payload))
            {
                case PairingParse.Ok:
                    if (payload.Peer == Kind) Begin(payload);
                    else connection.Refuse(PeerKinds.WrongKind(Kind));
                    break;
                case PairingParse.VersionUnsupported:
                    connection.Refuse("That code needs a newer HUD or " + PeerKinds.NameOf(Kind) + " app.");
                    break;
                default: connection.Refuse("That is not a pairing code."); break;
            }
        }

        /// <summary>Pairs by the code shown on the PC or phone. Otherwise like <see cref="Pair"/>.</summary>
        /// <param name="address">A local IP address; it may carry its own ":port".</param>
        /// <param name="port">0 for the usual one; ignored if the address carries one.</param>
        /// <param name="code">As typed.</param>
        public void PairWithCode(string address, int port, string code)
        {
            string typed = (address ?? "").Trim();
            if (port != 0 && typed.IndexOf(':') < 0) typed += ":" + port;
            PairingPayload payload;
            switch (PairingPayload.TryParseTyped(typed, code, out payload, Kind))
            {
                case PairingParse.Ok: Begin(payload); break;
                case PairingParse.BadCode: connection.Refuse(PairingForm.BadCode); break;
                default: connection.Refuse(PairingForm.NeedAddressFor(Kind)); break;
            }
        }

        void Begin(PairingPayload payload)
        {
            if (!dropped) connection.Pair(payload);
        }

        /// <summary>
        /// Gives up a running pairing attempt and goes back to what was paired before, if anything. Does
        /// nothing when none is running.
        /// </summary>
        public void Abort()
        {
            if (!dropped) connection.Abort();
        }

        /// <summary>
        /// Unpairs; synced content stays on both sides. Without a link the other side is not told, and
        /// goes on listing this headset until it is removed there.
        /// </summary>
        public void Forget()
        {
            if (!dropped) connection.Forget();
        }

        /// <summary>Tries now instead of waiting, for example after the other side refused.</summary>
        public void Reconnect()
        {
            if (!dropped) connection.Reconnect();
        }

        // ---- For the service

        /// <summary>A link is about to sync, so whose clock counts must be settled now.</summary>
        internal event Action Opening;

        internal PairingRecord Record { get { return connection.Record; } }

        internal bool IsPaired { get { return connection.IsPaired; } }

        internal void Start()
        {
            connection.Start();
            shownState = State;
            shownName = Name;
        }

        internal void Stop() { connection.Stop(); }

        /// <summary>The app ends: nothing is told of it.</summary>
        internal void Drop()
        {
            dropped = true;
            up = false;
            LinkReset();
            connection.Drop();
        }

        internal void TickConnection(long nowMs, long utcMs) { connection.Tick(nowMs, utcMs); }

        internal void TickSync(long nowMs, long utcMs)
        {
            if (!sync.Tick(nowMs, utcMs)) connection.Fail(sync.FailCode);
        }

        internal void ShowChanges()
        {
            bool synced = LastSyncUtcMs > 0;
            if (State == shownState && Reason == shownReason && Name == shownName && synced == shownSynced) return;
            shownSynced = synced;
            shownState = State;
            shownReason = Reason;
            shownName = Name;
            Changed?.Invoke();
        }

        // ---- The link

        /// <summary>Between <see cref="Connected"/> and <see cref="Disconnected"/>.</summary>
        protected bool IsLinked { get { return up; } }

        protected bool Send(LinkMessage message) { return connection.Send(message); }

        /// <summary>A link has started or ended: whatever was asked of the one before is over.</summary>
        protected virtual void LinkReset() { }

        /// <summary>True for a message that has nothing to do with syncing and was dealt with here.</summary>
        protected virtual bool Handle(LinkMessage message) { return false; }

        void Receive(LinkMessage message)
        {
            if (!Handle(message)) sync.Receive(message, HudTime.Now.UtcMs);
        }

        void LinkUp()
        {
            PairingRecord record = connection.Record;
            byte[] secret;
            if (record == null || !record.TryGetSecret(out secret)) return;
            LinkReset();
            Opening?.Invoke();
            sync.Start(connection.Send, connection.OffsetMs, HudTime.Now.UtcMs, connection.DocKinds);
            up = true;
            Connected?.Invoke();
        }

        void LinkDown()
        {
            sync.Stop();
            LinkReset();
            if (!up) return;    // there was no link to lose
            up = false;
            Disconnected?.Invoke();
        }
    }
}
