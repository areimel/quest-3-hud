using System;
using System.Collections.Generic;
using System.Text;

namespace Hud.Core
{
    public enum LinkPhase
    {
        Connecting,
        /// <summary>Said hello, waiting for <c>challenge</c>.</summary>
        Greeting,
        /// <summary>Making the key; slow with a typed code.</summary>
        Proving,
        /// <summary>Sent the proof, waiting for <c>welcome</c>.</summary>
        Proven,
        /// <summary>Both sides are proven; the clock is being measured.</summary>
        Measuring,
        Open,
        Ended
    }

    /// <summary>
    /// One connection to the PC, from the socket to its end: handshake, clock, ping and time limits. It
    /// is polled, and raises its events inside <see cref="Tick"/>. Time comes in: a clock that only runs
    /// forward for limits, and the wall clock for the protocol's times.
    /// </summary>
    public sealed class LinkClient
    {
        /// <summary>How long one address may take to answer (protocol 3.2).</summary>
        public const int OpenTimeoutMs = 3000;
        /// <summary>Applying documents takes time, so a burst is spread over frames.</summary>
        const int MaxMessagesPerTick = 4;

        readonly ILinkTransport transport;
        readonly LinkHandshake handshake;
        readonly string address, deviceName, appVersion;
        readonly int port;
        readonly LinkClock clock = new LinkClock();
        bool started, awaitingPong, tookDocuments, pingSoon;
        long stepSinceMs, heardMs, pingedMs;    // forward clock
        long pingSentUtcMs;

        public LinkClient(ILinkTransport transport, string address, int port, LinkHandshake handshake,
            string deviceName, string appVersion)
        {
            this.transport = transport;
            this.address = address;
            this.port = port;
            this.handshake = handshake;
            this.deviceName = deviceName;
            this.appVersion = appVersion;
        }

        public LinkPhase Phase { get; private set; } = LinkPhase.Connecting;

        /// <summary>
        /// Asked with the wall clock at every ping for <see cref="PingMessage.LinkMs"/>; null, or a null
        /// answer, leaves the field out.
        /// </summary>
        public Func<long, long?> LinkMs { get; set; }

        /// <summary>PC time minus headset time, once <see cref="LinkPhase.Open"/>.</summary>
        public long OffsetMs { get; private set; }

        /// <summary>The PC has proved itself. The handler may close the link.</summary>
        public event Action<LinkWelcome> Welcomed;
        /// <summary>The clock is measured, so syncing can start.</summary>
        public event Action Ready;
        /// <summary><see cref="OffsetMs"/> was corrected later on.</summary>
        public event Action ClockMoved;
        /// <summary>A message after the handshake, other than ping, pong and error.</summary>
        public event Action<LinkMessage> Received;
        /// <summary>Raised once, but not after <see cref="Close"/> or <see cref="Drop"/>.</summary>
        public event Action<LinkEnd> Ended;

        bool Authenticated { get { return Phase == LinkPhase.Measuring || Phase == LinkPhase.Open; } }

        public void Tick(long nowMs, long utcMs)
        {
            if (Phase == LinkPhase.Ended) return;
            if (!started)
            {
                started = true;
                stepSinceMs = heardMs = nowMs;
                transport.Connect(new Uri("ws://" + address + ":" + port + LinkProtocol.LinkPath));
            }

            TransportEvent next;
            tookDocuments = false;      // applying a message of documents is enough for one frame
            for (int i = 0; i < MaxMessagesPerTick && !tookDocuments && Phase != LinkPhase.Ended
                && transport.TryReceive(out next); i++)
            {
                heardMs = nowMs;
                Handle(next, nowMs, utcMs);
            }
            if (Phase == LinkPhase.Proving) Prove(nowMs);
            if (Phase != LinkPhase.Ended) CheckTimes(nowMs, utcMs);
        }

        /// <summary>False when the link is not up; the end is then reported by a later tick.</summary>
        public bool Send(LinkMessage message)
        {
            return Phase != LinkPhase.Ended && transport.Send(LinkMessages.Write(message));
        }

        /// <summary>Pings on the next tick once the link is open, rather than when the next one is due.</summary>
        public void PingSoon() { pingSoon = true; }

        /// <summary>Sends what is queued and closes, on this side's own wish.</summary>
        public void Close(int closeCode)
        {
            if (Phase == LinkPhase.Ended) return;
            Phase = LinkPhase.Ended;
            transport.Close(closeCode);
        }

        /// <summary>Lets go of the socket at once, for when the app ends.</summary>
        public void Drop()
        {
            Phase = LinkPhase.Ended;
            transport.Dispose();
        }

        /// <summary>Tells the PC what went wrong, closes and reports the end.</summary>
        /// <param name="code">One of <see cref="LinkErrors"/>.</param>
        public void Fail(string code)
        {
            if (Phase == LinkPhase.Ended) return;
            Send(new ErrorMessage { Code = code, Message = "The headset closed the link." });
            End(LinkEnd.Failed(code, handshake.Peer), LinkEnd.CloseCodeOf(code));
        }

        void End(LinkEnd end, int closeCode)
        {
            Close(closeCode);
            Ended?.Invoke(end);
        }

        void Handle(TransportEvent next, long nowMs, long utcMs)
        {
            switch (next.Kind)
            {
                case TransportEventKind.Opened:
                    Send(handshake.Hello(deviceName, appVersion));
                    Enter(LinkPhase.Greeting, nowMs);
                    break;
                case TransportEventKind.Closed:
                    End(Phase == LinkPhase.Connecting
                        ? LinkEnd.Unreachable(next.Error ?? "closed while connecting", handshake.Peer)
                        : LinkEnd.FromClose(next.CloseCode, next.Error, handshake.Peer), LinkClose.Normal);
                    break;
                case TransportEventKind.Text:
                    if (Authenticated) HandleMessage(next.Text, next.ReceivedMs, nowMs, utcMs);
                    else HandleStep(next.Text, nowMs, utcMs);
                    break;
            }
        }

        void Enter(LinkPhase phase, long nowMs)
        {
            Phase = phase;
            stepSinceMs = nowMs;
        }

        /// <summary>Before <c>welcome</c>: only the message the step waits for, or an error.</summary>
        void HandleStep(string text, long nowMs, long utcMs)
        {
            if (Encoding.UTF8.GetByteCount(text) > LinkProtocol.MaxMessageBytesBeforeAuth)
            {
                Fail(LinkErrors.TooLarge);
                return;
            }
            LinkMessage message;
            if (LinkMessages.Read(text, out message) != LinkRead.Ok)
            {
                Fail(LinkErrors.BadMessage);
                return;
            }

            if (message is ErrorMessage error)
                End(LinkEnd.FromError(error.Code, handshake.Mode, handshake.Peer), LinkClose.Normal);
            else if (Phase == LinkPhase.Greeting && message is ChallengeMessage challenge)
            {
                LinkEnd end = handshake.OnChallenge(challenge);
                if (end == null) Enter(LinkPhase.Proving, nowMs);
                else if (end.Kind == LinkEndKind.WrongPc) End(end, LinkClose.Normal);    // told nothing more
                else Fail(LinkErrors.BadMessage);
            }
            else if (Phase == LinkPhase.Proven && message is WelcomeMessage reply)
            {
                LinkWelcome welcome = handshake.OnWelcome(reply);
                if (welcome == null)
                {
                    End(LinkEnd.WrongPc(handshake.Peer), LinkClose.Normal);
                    return;
                }
                // The port that worked, whatever the PC believes it to be.
                welcome.Address = address;
                welcome.Port = port;
                Enter(LinkPhase.Measuring, nowMs);
                Welcomed?.Invoke(welcome);
                if (Phase == LinkPhase.Measuring) Ping(nowMs, utcMs);
            }
            else Fail(LinkErrors.BadMessage);
        }

        void Prove(long nowMs)
        {
            LinkEnd end;
            AuthMessage auth = handshake.TryAuth(out end);
            if (end != null) Fail(LinkErrors.Internal);
            else if (auth != null)
            {
                Send(auth);
                Enter(LinkPhase.Proven, nowMs);
            }
        }

        void HandleMessage(string text, long receivedMs, long nowMs, long utcMs)
        {
            LinkMessage message;
            LinkRead read = LinkMessages.Read(text, out message);
            if (read == LinkRead.UnknownType) return;
            if (read == LinkRead.Bad || (message is DocsMessage docs
                && (docs.Docs.Count > LinkProtocol.MaxDocumentsPerMessage || RepeatsAnId(docs.Docs))))
                Fail(LinkErrors.BadMessage);
            else if (message is PongMessage pong) HandlePong(pong, nowMs, utcMs);
            else if (message is ErrorMessage error)
                End(LinkEnd.FromError(error.Code, LinkModes.Resume, handshake.Peer), LinkClose.Normal);
            else
            {
                tookDocuments = message is DocsMessage;
                message.ReceivedMs = receivedMs;
                Received?.Invoke(message);
            }
        }

        static bool RepeatsAnId(List<LinkDocument> documents)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LinkDocument document in documents)
                if (!seen.Add(document.Id)) return true;
            return false;
        }

        void HandlePong(PongMessage pong, long nowMs, long utcMs)
        {
            if (!awaitingPong || pong.SentMs != pingSentUtcMs) return;
            awaitingPong = false;
            clock.Add(pong.SentMs, utcMs, pong.PcMs);

            if (Phase == LinkPhase.Measuring)
            {
                stepSinceMs = nowMs;
                if (!clock.Measured)
                {
                    Ping(nowMs, utcMs);
                    return;
                }
                OffsetMs = clock.OffsetMs;
                Phase = LinkPhase.Open;
                Ready?.Invoke();
            }
            else if (Math.Abs(clock.OffsetMs - OffsetMs) > LinkClock.ToleranceMs)
            {
                OffsetMs = clock.OffsetMs;
                ClockMoved?.Invoke();
            }
        }

        void Ping(long nowMs, long utcMs)
        {
            pingedMs = nowMs;
            pingSentUtcMs = utcMs;
            awaitingPong = true;
            pingSoon = false;
            Send(new PingMessage { SentMs = utcMs, LinkMs = LinkMs?.Invoke(utcMs) });
        }

        void CheckTimes(long nowMs, long utcMs)
        {
            long waited = nowMs - stepSinceMs;
            switch (Phase)
            {
                case LinkPhase.Connecting:
                    if (waited >= OpenTimeoutMs) End(LinkEnd.Unreachable(null, handshake.Peer), LinkClose.Normal);
                    break;
                case LinkPhase.Greeting:
                case LinkPhase.Proven:
                case LinkPhase.Measuring:
                    if (waited >= LinkProtocol.StepTimeoutMs) Fail(LinkErrors.Timeout);
                    break;
                case LinkPhase.Open:
                    if (nowMs - heardMs >= LinkProtocol.SilenceTimeoutMs) Fail(LinkErrors.Timeout);
                    else if (pingSoon || nowMs - pingedMs >= LinkProtocol.PingIntervalMs) Ping(nowMs, utcMs);
                    break;
            }
        }
    }
}
