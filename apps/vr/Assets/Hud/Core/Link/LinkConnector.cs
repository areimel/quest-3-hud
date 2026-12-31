using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hud.Core
{
    /// <summary>Where to connect and as whom.</summary>
    public sealed class LinkTarget
    {
        public LinkCredentials Who { get; set; }
        /// <summary>Tried in this order.</summary>
        public List<string> Addresses { get; set; } = new List<string>();
        public int Port { get; set; } = LinkProtocol.DefaultPort;
        /// <summary>For pairing: give up after every address was tried once.</summary>
        public bool Once { get; set; }

        /// <summary>
        /// One more address to try when all of <see cref="Addresses"/> failed, or null: on a phone's
        /// hotspot the phone is the gateway. The handshake proves who answers, so a wrong one is harmless.
        /// </summary>
        public Func<string> LastResort { get; set; }
    }

    public enum ConnectorState
    {
        Idle,
        Trying,
        /// <summary>The PC has proved itself.</summary>
        Linked,
        /// <summary>Between two attempts.</summary>
        Waiting,
        /// <summary>Gave up; <see cref="LinkConnector.RetryNow"/> tries again.</summary>
        Stopped
    }

    /// <summary>
    /// Keeps a link to one PC or phone up: tries its addresses, waits longer after each failure, and stops
    /// when the PC refuses (protocol 4.5 and 7.6). A phone's refusal stops it only when the phone has proved
    /// itself or this is a pairing attempt (section 12.1). Polled, like <see cref="LinkClient"/>.
    /// </summary>
    public sealed class LinkConnector
    {
        /// <summary>The waits after one failure, two and so on; the last one then repeats.</summary>
        public static readonly IReadOnlyList<int> ReconnectDelaysMs = Array.AsReadOnly(new[] { 1000, 2000, 5000, 10000, 30000 });
        /// <summary>A link that lasted this long starts the delays over.</summary>
        const long SteadyMs = 30000;

        readonly Func<bool, ILinkTransport> createTransport;
        readonly Func<string, byte[], Task<byte[]>> codeKey;
        readonly string deviceName, appVersion;
        LinkTarget target;
        LinkClient client;
        LinkEnd refusal, failure;   // of this round over the addresses
        LinkEnd unreachable;        // of this round, at an address the target remembers
        int addressIndex, failures;
        List<string> round;         // the addresses of this round
        bool askedLastResort;
        long nowMs, linkedMs, retryMs;
        bool socketWorks;
        Func<long, long?> linkMs;

        /// <param name="createTransport">True for the platform's socket, false for the plain TCP one.</param>
        public LinkConnector(Func<bool, ILinkTransport> createTransport, string deviceName, string appVersion,
            Func<string, byte[], Task<byte[]>> codeKey = null)
        {
            this.createTransport = createTransport;
            this.deviceName = deviceName;
            this.appVersion = appVersion;
            this.codeKey = codeKey;
        }

        public ConnectorState State { get; private set; } = ConnectorState.Idle;

        /// <summary>The plain TCP socket is in use, because the platform's failed.</summary>
        public bool UsesFallback { get; private set; }

        /// <summary><see cref="LinkClient.LinkMs"/> of every client opened from now on, and of the present one.</summary>
        public Func<long, long?> LinkMs
        {
            get { return linkMs; }
            set
            {
                linkMs = value;
                if (client != null) client.LinkMs = value;
            }
        }

        /// <summary>The clock offset of the link that is up.</summary>
        public long OffsetMs { get { return client != null ? client.OffsetMs : 0; } }

        public event Action<LinkWelcome> Welcomed;
        public event Action Ready;
        public event Action ClockMoved;
        public event Action<LinkMessage> Received;

        /// <summary>
        /// A link that was up has ended, or a round over all addresses has failed. <see cref="State"/>
        /// already says what follows. The handler may start another target.
        /// </summary>
        public event Action<LinkEnd> Ended;

        /// <summary>Drops whatever was going on and connects to this PC.</summary>
        public void Start(LinkTarget newTarget)
        {
            Stop(LinkClose.Normal);
            target = newTarget;
            failures = 0;
            BeginRound();
        }

        /// <summary>Keeps the present link but uses this target from the next connect on.</summary>
        public void Adopt(LinkTarget newTarget) { target = newTarget; }

        /// <summary>Closes without raising <see cref="Ended"/>. What was sent before still goes out.</summary>
        public void Stop(int closeCode)
        {
            LinkClient old = client;
            client = null;
            target = null;
            State = ConnectorState.Idle;
            if (old != null) old.Close(closeCode);
        }

        /// <summary>For when the app ends: lets go of the socket without a goodbye.</summary>
        public void Drop()
        {
            LinkClient old = client;
            client = null;
            Stop(LinkClose.Normal);
            if (old != null) old.Drop();
        }

        /// <summary>Tries at once if it is waiting or has given up.</summary>
        public void RetryNow()
        {
            if (target == null || (State != ConnectorState.Waiting && State != ConnectorState.Stopped)) return;
            failures = 0;
            BeginRound();
        }

        public bool Send(LinkMessage message)
        {
            return State == ConnectorState.Linked && client != null && client.Send(message);
        }

        /// <summary><see cref="LinkClient.PingSoon"/> of the present client, if there is one.</summary>
        public void PingSoon()
        {
            if (client != null) client.PingSoon();
        }

        /// <summary>Ends the present link with an error, after which it is tried again.</summary>
        public void Fail(string code)
        {
            if (client != null) client.Fail(code);
        }

        /// <param name="forwardMs">A clock that never goes back.</param>
        public void Tick(long forwardMs, long utcMs)
        {
            nowMs = forwardMs;
            if (State == ConnectorState.Waiting && nowMs >= retryMs) BeginRound();
            if (client != null) client.Tick(forwardMs, utcMs);
        }

        void BeginRound()
        {
            addressIndex = 0;
            refusal = failure = unreachable = null;
            round = new List<string>(target.Addresses);
            askedLastResort = false;
            if (round.Count == 0) AddLastResort();
            if (round.Count == 0) GiveUp(LinkEnd.Unreachable(null, target.Who.Peer));
            else Open();
        }

        /// <summary>Asks once a round, and only when the saved addresses are used up.</summary>
        void AddLastResort()
        {
            if (askedLastResort || target.LastResort == null) return;
            askedLastResort = true;
            string address;
            try { address = target.LastResort(); }
            catch (Exception) { return; }     // the platform could not say, which is the same as not knowing
            if (PairingPayload.IsLocalIPv4(address) && !round.Contains(address)) round.Add(address);
        }

        void Open()
        {
            State = ConnectorState.Trying;
            var handshake = new LinkHandshake(target.Who, codeKey);
            var next = new LinkClient(CreateTransport(), round[addressIndex], target.Port, handshake,
                deviceName, appVersion);
            next.LinkMs = linkMs;
            next.Welcomed += welcome =>
            {
                State = ConnectorState.Linked;
                socketWorks = true;
                linkedMs = nowMs;
                Welcomed?.Invoke(welcome);
            };
            next.Ready += () => Ready?.Invoke();
            next.ClockMoved += () => ClockMoved?.Invoke();
            next.Received += message => Received?.Invoke(message);
            next.Ended += end => ClientEnded(next, end);
            client = next;
        }

        ILinkTransport CreateTransport()
        {
            if (UsesFallback) return createTransport(false);
            try { return createTransport(true); }
            catch (Exception)   // a platform without that socket says so in its constructor
            {
                UsesFallback = true;
                return createTransport(false);
            }
        }

        void ClientEnded(LinkClient ended, LinkEnd end)
        {
            if (ended != client) return;
            client = null;
            if (State == ConnectorState.Linked)
            {
                if (nowMs - linkedMs >= SteadyMs) failures = 0;
                if (end.Kind == LinkEndKind.Refused) GiveUp(end);
                else WaitAfter(end);
                return;
            }

            if (end.Kind != LinkEndKind.Unreachable) socketWorks = true;
            if (end.SocketAtFault && !socketWorks && !UsesFallback)
            {
                UsesFallback = true;
                Open();     // the same address again
                return;
            }

            if (end.Kind == LinkEndKind.Refused)
            {
                refusal = end;
                if (target.Once)
                {
                    GiveUp(end);
                    return;
                }
                // Another PC may have taken over this address, so the others still get a chance.
            }
            // The last resort is only a guess at where the peer is, so finding nothing there says nothing.
            if (end.Kind == LinkEndKind.Unreachable && target.Addresses.Contains(round[addressIndex])) unreachable = end;
            // "Could not reach" says the least, so it does not replace another reason.
            if (failure == null || end.Kind != LinkEndKind.Unreachable) failure = end;
            if (++addressIndex >= round.Count) AddLastResort();
            if (addressIndex < round.Count)
            {
                Open();
                return;
            }

            // A socket class that hangs looks just like a PC that is off, so the two take turns until one works.
            if (!socketWorks) UsesFallback = !UsesFallback;
            // A phone's address is not stable and this refusal came before any proof, so it may be a
            // stranger's: keep trying, and if a remembered address gave no answer, say that the phone was not
            // reached rather than repeat it.
            if (target.Who.Peer == PeerKind.Phone && !target.Once)
                WaitAfter(failure.Kind == LinkEndKind.Refused && unreachable != null ? unreachable : failure);
            else if (refusal != null || target.Once) GiveUp(refusal ?? failure);
            else WaitAfter(failure);
        }

        void GiveUp(LinkEnd end)
        {
            State = ConnectorState.Stopped;
            Ended?.Invoke(end);
        }

        void WaitAfter(LinkEnd end)
        {
            State = ConnectorState.Waiting;
            retryMs = nowMs + ReconnectDelaysMs[Math.Min(failures, ReconnectDelaysMs.Count - 1)];
            failures++;
            Ended?.Invoke(end);
        }
    }
}
