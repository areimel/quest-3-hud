using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>What to tell the wearer about the PC.</summary>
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
    /// The pairing and the link that follows from it: who the PC is, connecting to it, and pointing the
    /// Scan describer at it (protocol section 3). Knows nothing of syncing. Never logs a code, a key or
    /// the QR text.
    /// </summary>
    public sealed class LinkConnection
    {
        const long NetworkCheckMs = 1000;
        const string DefaultPcName = "your PC";

        readonly ILinkFiles files;
        readonly LinkScanServer scanServer;
        readonly string deviceId;
        readonly LinkConnector connector;
        PairingRecord record;       // null when not paired
        bool pairing, stopped = true, online = true;
        long networkAtMs;

        /// <param name="record">As loaded; null when not paired.</param>
        /// <param name="deviceId">What this headset pairs as from now on.</param>
        public LinkConnection(LinkParts parts, PairingRecord record, string deviceId, LinkScanServer scanServer)
        {
            files = parts.Files;
            this.record = record;
            this.deviceId = deviceId;
            this.scanServer = scanServer;
            connector = new LinkConnector(parts.CreateTransport, SystemInfo.deviceModel, Application.version);
            connector.Welcomed += Welcomed;
            connector.Ready += () => Up?.Invoke();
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
        /// <summary>The PC, by name, has ended the pairing.</summary>
        public event Action<string> UnpairedByPc;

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
            Down?.Invoke();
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

            bool saved = files.SavePairing(updated);
            if (pairing && !saved)
            {
                FailAttempt("The pairing could not be saved.");
                return;
            }
            if (!saved) Log("the PC's present addresses were not saved");

            bool describes = !pairing && scanServer.IsAt(record);
            record = updated;
            Reason = null;
            connector.Adopt(Target());
            if (pairing)
            {
                pairing = false;
                Attempt = new PairStatus(PairStage.Paired, "Paired with " + NameOf(record));
                scanServer.Point(welcome.Address, welcome.Port, welcome.DeviceSecret, true);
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
            Down?.Invoke();
            scanServer.Clear(record);
            if (!files.DeletePairing()) Debug.LogWarning("[HUD] Link: the pairing file could not be removed.");
            record = null;
            Reason = null;
            Log("unpaired");
        }

        static string NameOf(PairingRecord pc)
        {
            string name = LineText.Flat(pc.PcName, LinkProtocol.MaxDeviceNameLength);
            return name.Length > 0 ? name : DefaultPcName;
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
                    Secret = secret
                },
                Addresses = new List<string>(record.Addresses),
                Port = record.Port
            };
        }

        /// <summary>The app runs: connects to the paired PC, if there is one.</summary>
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
            Down?.Invoke();
        }

        /// <summary>The app ends: lets go of the socket at once.</summary>
        public void Drop()
        {
            stopped = true;
            pairing = false;
            connector.Drop();
            Down?.Invoke();
        }

        /// <summary>Tries now instead of waiting, also after the PC refused.</summary>
        public void Reconnect()
        {
            if (!pairing) connector.RetryNow();
        }

        void Receive(LinkMessage message)
        {
            if (!(message is UnpairMessage))
            {
                Received?.Invoke(message);
                return;
            }
            string name = NameOf(record);
            Unpair();
            UnpairedByPc?.Invoke(name);
        }

        void LinkEnded(LinkEnd end)
        {
            Down?.Invoke();
            // While the PC is off, every retry ends the same way: once is enough for the log.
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

        static void Log(string text) { Debug.Log("[HUD] Link: " + text); }
    }
}
