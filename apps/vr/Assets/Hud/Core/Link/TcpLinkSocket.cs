using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hud.Core
{
    /// <summary>
    /// A minimal RFC 6455 client over TCP, for <c>ws://</c> only, in case <c>ClientWebSocket</c> fails on
    /// the headset. No extensions, subprotocols, proxies or redirects.
    /// </summary>
    public sealed class TcpLinkSocket : LinkTransportBase
    {
        private const string AcceptSuffix = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private const int MaxHeaderBytes = 8192;
        private const int OpContinuation = 0x0;
        private const int OpText = 0x1;
        private const int OpBinary = 0x2;
        private const int OpClose = 0x8;
        private const int OpPing = 0x9;
        private const int OpPong = 0xA;

        // Pongs come from the read loop and everything else from the write loop.
        private readonly SemaphoreSlim writeLock = new SemaphoreSlim(1, 1);
        private readonly byte[] received = new byte[8192];
        // Frame headers. Only the one receive loop reads them.
        private readonly byte[] head = new byte[8];
        private int start;
        private int end;
        private TcpClient client;
        private NetworkStream stream;

        // The data frame being read, and the message it belongs to.
        private int remaining;
        private bool final;
        private bool inMessage;
        private bool binary;

        public TcpLinkSocket(int connectTimeoutMs = LinkProtocol.StepTimeoutMs,
            int maxMessageBytes = LinkProtocol.MaxMessageBytes) : base(connectTimeoutMs, maxMessageBytes)
        {
        }

        protected override async Task OpenAsync(Uri uri, CancellationToken token)
        {
            if (uri.Scheme != "ws") throw new NotSupportedException();
            IPAddress address;
            if (IPAddress.TryParse(uri.DnsSafeHost, out address))
            {
                client = new TcpClient(address.AddressFamily);
                await client.ConnectAsync(address, uri.Port).ConfigureAwait(false);
            }
            else
            {
                client = new TcpClient();
                await client.ConnectAsync(uri.DnsSafeHost, uri.Port).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            client.NoDelay = true;
            stream = client.GetStream();

            var key = Convert.ToBase64String(LinkProof.RandomBytes(16));
            var request = Encoding.ASCII.GetBytes(
                "GET " + uri.PathAndQuery + " HTTP/1.1\r\nHost: " + uri.Authority +
                "\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13" +
                "\r\nSec-WebSocket-Key: " + key + "\r\n\r\n");
            await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
            CheckResponse(await ReadHeaderAsync(token).ConfigureAwait(false), key);
        }

        private async Task<string> ReadHeaderAsync(CancellationToken token)
        {
            var header = new StringBuilder();
            var one = new byte[1];
            while (header.Length < MaxHeaderBytes)
            {
                await ReadExactAsync(one, 1, token).ConfigureAwait(false);
                header.Append((char)one[0]);
                var n = header.Length;
                if (n >= 4 && header[n - 1] == '\n' && header[n - 2] == '\r' && header[n - 3] == '\n')
                    return header.ToString();
            }

            throw new InvalidDataException();
        }

        private static void CheckResponse(string header, string key)
        {
            var lines = header.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || !lines[0].StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
                throw new InvalidDataException();

            string expected;
            using (var sha = SHA1.Create())
                expected = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + AcceptSuffix)));

            var accepted = false;
            for (var i = 1; i < lines.Length; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon < 0) continue;
                var name = lines[i].Substring(0, colon).Trim();
                var value = lines[i].Substring(colon + 1).Trim();
                if (name.Equals("Sec-WebSocket-Extensions", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                if (name.Equals("Sec-WebSocket-Accept", StringComparison.OrdinalIgnoreCase))
                    accepted = value == expected;
            }

            if (!accepted) throw new InvalidDataException();
        }

        protected override async Task<Chunk> ReadAsync(byte[] buffer, CancellationToken token)
        {
            while (true)
            {
                if (remaining > 0 || (inMessage && final))
                {
                    var count = Math.Min(remaining, buffer.Length);
                    await ReadExactAsync(buffer, count, token).ConfigureAwait(false);
                    remaining -= count;
                    var done = remaining == 0 && final;
                    var chunk = new Chunk { Count = count, End = done, Binary = binary };
                    if (done) inMessage = final = false;
                    return chunk;
                }

                await ReadExactAsync(head, 2, token).ConfigureAwait(false);
                var fin = (head[0] & 0x80) != 0;
                var opcode = head[0] & 0x0F;
                // No extension was agreed, and a server never masks.
                if ((head[0] & 0x70) != 0 || (head[1] & 0x80) != 0) throw new InvalidDataException();

                long length = head[1] & 0x7F;
                if (length >= 126)
                {
                    var size = length == 126 ? 2 : 8;
                    await ReadExactAsync(head, size, token).ConfigureAwait(false);
                    length = 0;
                    for (var i = 0; i < size; i++) length = (length << 8) | head[i];
                }

                if (length < 0 || length > int.MaxValue) throw new InvalidDataException();

                if (opcode >= OpClose)
                {
                    if (!fin || length > 125) throw new InvalidDataException();
                    var payload = new byte[(int)length];
                    await ReadExactAsync(payload, payload.Length, token).ConfigureAwait(false);
                    if (opcode == OpClose)
                    {
                        var code = payload.Length >= 2 ? (payload[0] << 8) | payload[1] : 1005;
                        return new Chunk { Closed = true, CloseCode = code };
                    }

                    if (opcode == OpPing) await WriteFrameAsync(OpPong, payload, token).ConfigureAwait(false);
                    else if (opcode != OpPong) throw new InvalidDataException();
                    continue;
                }

                if (opcode == OpContinuation)
                {
                    if (!inMessage) throw new InvalidDataException();
                }
                else
                {
                    if (inMessage || (opcode != OpText && opcode != OpBinary)) throw new InvalidDataException();
                    inMessage = true;
                    binary = opcode == OpBinary;
                }

                remaining = (int)length;
                final = fin;
            }
        }

        private async Task ReadExactAsync(byte[] target, int count, CancellationToken token)
        {
            var done = 0;
            while (done < count)
            {
                if (start == end)
                {
                    end = await stream.ReadAsync(received, 0, received.Length, token).ConfigureAwait(false);
                    start = 0;
                    if (end <= 0) throw new EndOfStreamException();
                }

                var take = Math.Min(count - done, end - start);
                Buffer.BlockCopy(received, start, target, done, take);
                start += take;
                done += take;
            }
        }

        protected override Task WriteTextAsync(byte[] utf8, CancellationToken token)
        {
            return WriteFrameAsync(OpText, utf8, token);
        }

        protected override Task WriteCloseAsync(int closeCode, CancellationToken token)
        {
            return WriteFrameAsync(OpClose, new[] { (byte)(closeCode >> 8), (byte)closeCode }, token);
        }

        /// <summary>One final, masked frame, as a client must send it.</summary>
        private async Task WriteFrameAsync(int opcode, byte[] payload, CancellationToken token)
        {
            var length = payload.Length;
            var extra = length < 126 ? 0 : length <= ushort.MaxValue ? 2 : 8;
            var frame = new byte[2 + extra + 4 + length];
            frame[0] = (byte)(0x80 | opcode);
            frame[1] = (byte)(0x80 | (extra == 0 ? length : extra == 2 ? 126 : 127));
            for (var i = 0; i < extra; i++) frame[2 + i] = (byte)((long)length >> (8 * (extra - 1 - i)));

            var mask = LinkProof.RandomBytes(4);
            Buffer.BlockCopy(mask, 0, frame, 2 + extra, 4);
            for (var i = 0; i < length; i++) frame[6 + extra + i] = (byte)(payload[i] ^ mask[i & 3]);

            await writeLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await stream.WriteAsync(frame, 0, frame.Length, token).ConfigureAwait(false);
            }
            finally
            {
                writeLock.Release();
            }
        }

        protected override void Abort()
        {
            try
            {
                var current = client;
                if (current != null) current.Close();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }
    }
}
