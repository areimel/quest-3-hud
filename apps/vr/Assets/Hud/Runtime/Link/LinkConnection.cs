using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>What to tell the wearer about a PC or a phone.</summary>
    public enum LinkStatus
    {
        Unpaired,
        /// <summary>A pairing attempt is running; see <see cref="LinkService.Status"/>.</summary>
        Pairing,
        Connecting,
        Connected,
        /// <summary>Paired, but the last attempt failed or the link broke; see <see cref="LinkService.Reason"/>.</summary>
        Offline
    }

    /// <summary>
    /// The pairing with one PC or phone and the link that follows from it: who it is, connecting to it,
    /// and for a PC pointing the Scan describer at it (protocol section 3). Knows nothing of syncing.
    /// Never logs a code, a key or the QR text.
    /// </summary>
    public sealed class LinkConnection
    {
        const long NetworkCheckMs = 1000;

        readonly ILinkFiles files;
        readonly PeerKind kind;
        readonly Func<string> gateway;
        readonly LinkScanServer scanServer;    // null for a phone
        readonly string deviceId;
        readonly LinkConnector connector;
        PairingRecord record;       // null when not paired
        bool pairing, stopped = true, online = true;
        bool linkUp;                // as last published
        long networkAtMs;

        /// <param name="kind">What this pairing is with.</param>
        /// <param name="record">As loaded; null when not paired.</param>
        /// <param name="deviceId">What this headset pairs as from now on.</param>
        /// <param name="scanServer">Null for a phone, which describes no scans.</param>
        public LinkConnection(LinkParts parts, PeerKind kind, PairingRecord record, string deviceId,
            LinkScanServer scanServer)
        {
            files = parts.Files;
            gateway = parts.Gateway;
            this.kind = kind;
            this.record = record;
            this.deviceId = deviceId;
            this.scanServer = scanServer;
            connector = new LinkConnector(parts.CreateTransport, SystemInfo.deviceModel, Application.version);
            connector.Welcomed += Welcomed;
            connector.Ready += RaiseUp;
            connector.ClockMoved += () => ClockMoved?.Invoke();
            connector.Received += Receive;
            connector.Ended += LinkEnded;
        }

        /// <summary>The link is up and its clock measured.</summary>
        public event Action Up;
        /// <summary>The link is gone, whoever ended it. Also raised when there was none.</summary>
        public event Action Down;
        public event Action ClockMoved;
        /// <summary>Any message but <c>unpair</c>.</summary>
        public event Action<LinkMessage> Received;
        /// <summary>The pairing has ended, or another PC or phone has taken its place.</summary>
        public event Action PairingGone;
        /// <summary>The PC or phone, by name, has ended the pairing.</summary>
        public event Action<string> UnpairedByPeer;

        public LinkStatus State
        {
            get
            {
                if (pairing) return LinkStatus.Pairing;
                if (record == null) return LinkStatus.Unpaired;
                if (connector.State == ConnectorState.Linked) return LinkStatus.Connected;
                return Reason == null ? LinkStatus.Connecting : LinkStatus.Offline;
            }
        }

        public string Reason { get; private set; }

        public string PcName { get { return record != null ? NameOf(record) : null; } }

        public bool IsPaired { get { return record != null; } }

        /// <summary>What the last <c>welcome</c> said the peer holds; null for all.</summary>
        public IReadOnlyList<string> DocKinds { get; private set; }

        /// <summary><see cref="LinkConnector.LinkMs"/>.</summary>
        public Func<long, long?> LinkMs { set { connector.LinkMs = value; } }

        /// <summary>Has the link ping now, so that the peer soon hears of a new link time.</summary>
        public void PingSoon() { connector.PingSoon(); }

        public bool UsesFallbackSocket { get { return connector.UsesFallback; } }

        public PairStatus Attempt { get; private set; } = new PairStatus(PairStage.Failed);

        /// <summary>The pairing in use, whose first address is the one the link runs over.</summary>
        public PairingRecord Record { get { return record; } }

        public long OffsetMs { get { return connector.OffsetMs; } }

        public bool Send(LinkMessage message) { return connector.Send(message); }

        /// <summary>Closes the link because of an error; it is tried again.</summary>
        public void Fail(string code) { connector.Fail(code); }

        // ---- Pairing

        /// <summary>Reports an attempt that could not even start.</summary>
        public void Refuse(string why)
        {
            Abort();
            Attempt = new PairStatus(PairStage.Failed, why);
        }

        public void Pair(PairingPayload payload)
        {
            if (stopped)
            {
                Refuse("Try again.");
                return;
            }
            RaiseDown();
            pairing = true;
            Attempt = new PairStatus(PairStage.Connecting);
            Log("pairing");
            connector.Start(new LinkTarget
            {
                Who = new LinkCredentials
                {
                    Mode = payload.Mode,
                    DeviceId = deviceId,
                    PcId = payload.PcId,
                    Peer = kind,
                    Secret = payload.Secret,
                    Code = payload.Code
                },
                Addresses = payload.Addresses,
                Port = payload.Port,
                Once = true
            });
        }

        public void Abort()
        {
            if (pairing) FailAttempt(null);
        }

        void FailAttempt(string why)
        {
            pairing = false;
            Attempt = new PairStatus(PairStage.Failed, why);
            connector.Stop(LinkClose.Normal);
            Connect();
        }

        void Welcomed(LinkWelcome welcome)
        {
            var updated = new PairingRecord
            {
                PcId = welcome.PcId,
                PcName = welcome.PcName,
                Addresses = new List<string> { welcome.Address },
                Port = welcome.Port,
                Secret = LinkProof.Base64Url(welcome.DeviceSecret),
                DeviceId = pairing ? deviceId : record.DeviceId
            };
            updated.Addresses.AddRange(welcome.Addresses);
            updated.Normalise();
            // A phone has another address at home than on its own hotspot, so earlier ones are kept.
            if (kind == PeerKind.Phone && record != null && record.PcId == updated.PcId)
                updated.KeepKnown(record.Addresses);

            bool saved = files.SavePairing(kind, updated);
            if (pairing && !saved)
            {
                FailAttempt("The pairing could not be saved.");
                return;
            }
            if (!saved) Log("the PC's present addresses were not saved");

            bool describes = !pairing && scanServer != null && scanServer.IsAt(record);
            bool replaced = record != null && record.PcId != updated.PcId;
            record = updated;
            if (replaced) PairingGone?.Invoke();
            DocKinds = welcome.DocKinds;
            Reason = null;
            connector.Adopt(Target());
            if (pairing)
            {
                pairing = false;
                Attempt = new PairStatus(PairStage.Paired, "Paired with " + NameOf(record));
                scanServer?.Point(welcome.Address, welcome.Port, welcome.DeviceSecret, true);
                Publish(new LinkPaired(PeerKinds.WireOf(kind), true));
            }
            else if (describes) scanServer.Follow(welcome.Address, welcome.Port, welcome.DeviceSecret);
            Log("connected");
        }

        /// <summary>Tells the PC if it can, and unpairs. Documents and revisions stay.</summary>
        public void Forget()
        {
            Abort();
            if (record == null) return;
            connector.Send(new UnpairMessage());
            Unpair();
        }

        void Unpair()
        {
            connector.Stop(LinkClose.Unpaired);
            RaiseDown();
            scanServer?.Clear(record);
            if (!files.DeletePairing(kind)) HudLog.Warn("link", Prefix + "the pairing file could not be removed.");
            record = null;
            DocKinds = null;
            Reason = null;
            Publish(new LinkPaired(PeerKinds.WireOf(kind), false));
            PairingGone?.Invoke();
            Log("unpaired");
        }

        string NameOf(PairingRecord peer)
        {
            string name = LineText.Flat(peer.PcName, LinkProtocol.MaxDeviceNameLength);
            return name.Length > 0 ? name : "your " + PeerKinds.NameOf(kind);
        }

        // ---- The link

        LinkTarget Target()
        {
            byte[] secret;
            record.TryGetSecret(out secret);
            return new LinkTarget
            {
                Who = new LinkCredentials
                {
                    Mode = LinkModes.Resume,
                    DeviceId = record.DeviceId,
                    PcId = record.PcId,
                    Peer = kind,
                    Secret = secret
                },
                Addresses = new List<string>(record.Addresses),
                Port = record.Port,
                LastResort = kind == PeerKind.Phone ? gateway : null
            };
        }

        /// <summary>The app runs: connects to the paired PC or phone, if there is one.</summary>
        public void Start()
        {
            stopped = false;
            Connect();
        }

        void Connect()
        {
            Reason = null;
            if (!stopped && record != null) connector.Start(Target());
        }

        /// <summary>The app is paused: closes the link and stays away until <see cref="Start"/>.</summary>
        public void Stop()
        {
            stopped = true;
            if (pairing) FailAttempt("Pairing stopped when the app was paused.");
            connector.Stop(LinkClose.Normal);
            RaiseDown();
        }

        /// <summary>The app ends: lets go of the socket at once.</summary>
        public void Drop()
        {
            stopped = true;
            pairing = false;
            connector.Drop();
            RaiseDown();
        }

        /// <summary>Tries now instead of waiting, also after the peer refused.</summary>
        public void Reconnect()
        {
            if (!pairing) connector.RetryNow();
        }

        void Receive(LinkMessage message)
        {
            if (!(message is UnpairMessage))
            {
                if (message is DoneMessage done) Publish(new LinkSynced(PeerKinds.WireOf(kind), done.Count));
                Received?.Invoke(message);
                return;
            }
            string name = NameOf(record);
            Unpair();
            UnpairedByPeer?.Invoke(name);
        }

        // ---- Telling

        void RaiseUp()
        {
            linkUp = true;
            Publish(new LinkChanged(PeerKinds.WireOf(kind), true));
            Up?.Invoke();
        }

        /// <summary><see cref="Down"/> is raised also without a link; only a link that was up is published.</summary>
        void RaiseDown()
        {
            if (linkUp) Publish(new LinkChanged(PeerKinds.WireOf(kind), false));
            linkUp = false;
            Down?.Invoke();
        }

        static void Publish<T>(in T e) where T : struct, IHudEvent { HudApp.Instance?.Events?.Publish(in e); }

        void LinkEnded(LinkEnd end)
        {
            RaiseDown();
            // While the peer is off, every retry ends the same way: once is enough for the log.
            if (pairing || end.Message != Reason) Log("ended, " + end.Detail);
            if (pairing) FailAttempt(end.Message);
            else Reason = end.Message;
        }

        /// <param name="nowMs">A clock that never goes back.</param>
        public void Tick(long nowMs, long utcMs)
        {
            if (stopped) return;
            WatchNetwork(nowMs);
            connector.Tick(nowMs, utcMs);
        }

        /// <summary>A network that comes back is worth a try at once.</summary>
        void WatchNetwork(long nowMs)
        {
            if (nowMs < networkAtMs) return;
            networkAtMs = nowMs + NetworkCheckMs;
            bool before = online;
            online = Application.internetReachability != NetworkReachability.NotReachable;
            if (online && !before && connector.State == ConnectorState.Waiting) connector.RetryNow();
        }

        string Prefix { get { return kind == PeerKind.Phone ? "Phone link: " : "Link: "; } }

        void Log(string text) { HudLog.Info("link", Prefix + text); }
    }
}
