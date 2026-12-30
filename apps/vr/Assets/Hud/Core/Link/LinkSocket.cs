using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hud.Core
{
    /// <summary>
    /// The queues and threads of an <see cref="ILinkTransport"/>. All socket work runs on the thread pool:
    /// one loop reads, one writes. A subclass only moves bytes.
    /// </summary>
    public abstract class LinkTransportBase : ILinkTransport
    {
        /// <summary>A piece of a text message, or the peer's close frame.</summary>
        protected struct Chunk
        {
            public int Count;
            public bool End;
            public bool Binary;
            public bool Closed;
            public int CloseCode;
        }

        private sealed class Closing
        {
            public int Send;
            public int Report;
            public string Error;
            public bool DropQueued;
        }

        private const int MaxQueuedMessages = 512;
        private const int MaxQueuedBytes = 8 * 1024 * 1024;
        private const int MaxUnreadChars = 8 * 1024 * 1024;
        private const int CloseTimeoutMs = 3000;
        private const int NoStatus = 1005;

        private readonly ConcurrentQueue<TransportEvent> inbox = new ConcurrentQueue<TransportEvent>();
        private readonly ConcurrentQueue<byte[]> outbox = new ConcurrentQueue<byte[]>();
        private readonly SemaphoreSlim outboxSignal = new SemaphoreSlim(0);
        // Never disposed: the caller and both loops may still cancel it after the connection is over.
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private readonly int connectTimeoutMs;
        private readonly int maxMessageBytes;
        private int state = (int)TransportState.Idle;
        private int finished;
        private int queuedBytes;
        private int unreadChars;
        private Closing closing;
        private string sendFailure;

        protected LinkTransportBase(int connectTimeoutMs, int maxMessageBytes)
        {
            this.connectTimeoutMs = connectTimeoutMs;
            this.maxMessageBytes = maxMessageBytes;
        }

        public TransportState State { get { return (TransportState)Volatile.Read(ref state); } }

        public void Connect(Uri uri)
        {
            if (!Move(TransportState.Idle, TransportState.Connecting)) return;
            Task.Run(() => RunAsync(uri));
        }

        public bool Send(string text)
        {
            if (text == null || State != TransportState.Open) return false;
            var bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length > maxMessageBytes)
            {
                BeginClose(LinkClose.TooLarge, LinkClose.TooLarge, "outgoing message too large", false);
                return false;
            }

            if (outbox.Count >= MaxQueuedMessages || Volatile.Read(ref queuedBytes) + bytes.Length > MaxQueuedBytes)
            {
                BeginClose(LinkClose.Internal, LinkClose.Internal, "send queue full", true);
                return false;
            }

            Interlocked.Add(ref queuedBytes, bytes.Length);
            outbox.Enqueue(bytes);
            outboxSignal.Release();
            return true;
        }

        public void Close(int closeCode)
        {
            if (Move(TransportState.Idle, TransportState.Closed)) return;
            if (Move(TransportState.Connecting, TransportState.Closing))
            {
                Task.Run(() => cancel.Cancel());
                return;
            }

            BeginClose(closeCode, closeCode, null, false);
        }

        public bool TryReceive(out TransportEvent next)
        {
            if (!inbox.TryDequeue(out next)) return false;
            if (next.Text != null) Interlocked.Add(ref unreadChars, -next.Text.Length);
            return true;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref state, (int)TransportState.Closed);
            // Off the caller's thread: cancelling runs continuations inline.
            Task.Run(() => cancel.Cancel());
        }

        protected abstract Task OpenAsync(Uri uri, CancellationToken token);

        /// <summary>Reads the next piece into the buffer. Control frames other than close are dealt with inside.</summary>
        protected abstract Task<Chunk> ReadAsync(byte[] buffer, CancellationToken token);

        protected abstract Task WriteTextAsync(byte[] utf8, CancellationToken token);

        protected abstract Task WriteCloseAsync(int closeCode, CancellationToken token);

        /// <summary>Drops the socket at once. Must not block or throw, and may be called more than once.</summary>
        protected abstract void Abort();

        private bool Move(TransportState from, TransportState to)
        {
            return Interlocked.CompareExchange(ref state, (int)to, (int)from) == (int)from;
        }

        private void BeginClose(int send, int report, string error, bool dropQueued)
        {
            var request = new Closing { Send = send, Report = report, Error = error, DropQueued = dropQueued };
            if (Interlocked.CompareExchange(ref closing, request, null) != null) return;
            Move(TransportState.Open, TransportState.Closing);
            cancel.CancelAfter(CloseTimeoutMs);
            outboxSignal.Release();
        }

        private void Finish(int closeCode, string error)
        {
            if (Interlocked.Exchange(ref finished, 1) != 0) return;
            Interlocked.Exchange(ref state, (int)TransportState.Closed);
            inbox.Enqueue(TransportEvent.Closed(closeCode, error));
        }

        private async Task RunAsync(Uri uri)
        {
            var token = cancel.Token;
            try
            {
                // Cancelling alone does not stop every pending socket call, so it also drops the socket.
                token.Register(Abort);
                var open = OpenAsync(uri, token);
                var timer = Task.Delay(connectTimeoutMs, token);
                if (await Task.WhenAny(open, timer).ConfigureAwait(false) != open)
                {
                    var ignored = open.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    Finish(0, token.IsCancellationRequested ? "closed while connecting" : "connect timed out");
                    return;
                }

                await open.ConfigureAwait(false);
                if (!Move(TransportState.Connecting, TransportState.Open))
                {
                    Finish(0, "closed while connecting");
                    return;
                }

                inbox.Enqueue(TransportEvent.Opened());
                var sending = Task.Run(() => SendLoopAsync(token));
                await ReceiveLoopAsync(token).ConfigureAwait(false);
                await sending.ConfigureAwait(false);
                Finish(closing.Report, closing.Error);
            }
            catch (Exception e)
            {
                // Only the type of an exception is kept: its message may quote headers or content.
                var request = Volatile.Read(ref closing);
                if (request != null) Finish(request.Report, request.Error);
                else Finish(0, Volatile.Read(ref sendFailure) ?? Describe(e));
            }
            finally
            {
                cancel.Cancel();
                Abort();
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken token)
        {
            var buffer = new byte[16384];
            var message = new MemoryStream();
            var utf8 = new UTF8Encoding(false, true);
            while (true)
            {
                var chunk = await ReadAsync(buffer, token).ConfigureAwait(false);
                if (chunk.Closed)
                {
                    var reply = chunk.CloseCode == NoStatus ? LinkClose.Normal : chunk.CloseCode;
                    BeginClose(reply, chunk.CloseCode, null, true);
                    return;
                }

                // After a bad message the rest is read and thrown away, so the peer still gets the close frame.
                var request = Volatile.Read(ref closing);
                if (request != null && request.DropQueued) continue;

                if (chunk.Binary)
                {
                    BeginClose(LinkClose.BadMessage, LinkClose.BadMessage, "binary message", true);
                    continue;
                }

                if (message.Length + chunk.Count > maxMessageBytes)
                {
                    BeginClose(LinkClose.TooLarge, LinkClose.TooLarge, "message too large", true);
                    continue;
                }

                message.Write(buffer, 0, chunk.Count);
                if (!chunk.End) continue;

                string text;
                try
                {
                    text = utf8.GetString(message.GetBuffer(), 0, (int)message.Length);
                }
                catch (ArgumentException)
                {
                    BeginClose(LinkClose.BadMessage, LinkClose.BadMessage, "text is not UTF-8", true);
                    continue;
                }

                message.SetLength(0);
                // Counted as well as measured, so a flood of tiny messages cannot grow the queue unbounded.
                while (Volatile.Read(ref unreadChars) > MaxUnreadChars || inbox.Count >= MaxQueuedMessages)
                    await Task.Delay(10, token).ConfigureAwait(false);
                Interlocked.Add(ref unreadChars, text.Length);
                inbox.Enqueue(TransportEvent.Message(text));
            }
        }

        /// <summary>The only writer of messages and close frames, as one send may be outstanding at a time.</summary>
        private async Task SendLoopAsync(CancellationToken token)
        {
            try
            {
                while (true)
                {
                    await outboxSignal.WaitAsync(token).ConfigureAwait(false);
                    // Read before draining, so everything queued before Close goes out first.
                    var request = Volatile.Read(ref closing);
                    byte[] message;
                    while ((request == null || !request.DropQueued) && outbox.TryDequeue(out message))
                    {
                        await WriteTextAsync(message, token).ConfigureAwait(false);
                        Interlocked.Add(ref queuedBytes, -message.Length);
                    }

                    if (request == null) continue;
                    await WriteCloseAsync(request.Send, token).ConfigureAwait(false);
                    return;
                }
            }
            catch (Exception e)
            {
                Interlocked.CompareExchange(ref sendFailure, "send failed: " + Describe(e), null);
                cancel.Cancel();
            }
        }

        private static string Describe(Exception e)
        {
            var cause = e.GetBaseException();
            var socket = cause as SocketException;
            return socket != null ? "SocketException " + socket.SocketErrorCode : cause.GetType().Name;
        }
    }

    /// <summary>The link over the platform's <see cref="ClientWebSocket"/>.</summary>
    public sealed class LinkSocket : LinkTransportBase
    {
        private readonly ClientWebSocket socket = new ClientWebSocket();

        public LinkSocket(int connectTimeoutMs = LinkProtocol.StepTimeoutMs,
            int maxMessageBytes = LinkProtocol.MaxMessageBytes) : base(connectTimeoutMs, maxMessageBytes)
        {
        }

        protected override Task OpenAsync(Uri uri, CancellationToken token)
        {
            // The protocol has its own ping.
            socket.Options.KeepAliveInterval = TimeSpan.Zero;
            return socket.ConnectAsync(uri, token);
        }

        protected override async Task<Chunk> ReadAsync(byte[] buffer, CancellationToken token)
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
            var closed = result.MessageType == WebSocketMessageType.Close;
            return new Chunk
            {
                Count = result.Count,
                End = result.EndOfMessage,
                Binary = result.MessageType == WebSocketMessageType.Binary,
                Closed = closed,
                CloseCode = closed ? (int)(result.CloseStatus ?? WebSocketCloseStatus.Empty) : 0
            };
        }

        protected override Task WriteTextAsync(byte[] utf8, CancellationToken token)
        {
            return socket.SendAsync(new ArraySegment<byte>(utf8), WebSocketMessageType.Text, true, token);
        }

        protected override Task WriteCloseAsync(int closeCode, CancellationToken token)
        {
            return socket.CloseOutputAsync((WebSocketCloseStatus)closeCode, null, token);
        }

        protected override void Abort()
        {
            try
            {
                socket.Abort();
                socket.Dispose();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }
    }

    public static class LinkTransports
    {
        /// <summary>A new transport for one connection; false picks the plain TCP fallback (ws:// only).</summary>
        public static ILinkTransport Create(bool preferManaged)
        {
            if (preferManaged) return new LinkSocket();
            return new TcpLinkSocket();
        }
    }
}
