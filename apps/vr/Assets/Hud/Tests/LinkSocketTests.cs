using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Both transports against a small server on the loopback; true is the ClientWebSocket one.</summary>
    public class LinkSocketTests
    {
        private const int WaitMs = 10000;
        private const int Text = 0x1;
        private const int Continuation = 0x0;
        private const int Close = 0x8;
        private const int Ping = 0x9;
        private const int Pong = 0xA;

        private TcpListener listener;
        private TcpClient peer;
        private NetworkStream stream;
        private ILinkTransport link;

        [SetUp]
        public void SetUp()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
        }

        [TearDown]
        public void TearDown()
        {
            if (link != null) link.Dispose();
            if (peer != null) peer.Close();
            listener.Stop();
            link = null;
            peer = null;
        }

        private Uri Address
        {
            get { return new Uri("ws://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/link"); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Text_goes_both_ways(bool managed)
        {
            Open(LinkTransports.Create(managed));

            var message = "héllo " + new string('x', 70000);
            Assert.IsTrue(link.Send(message));
            Assert.AreEqual(message, Encoding.UTF8.GetString(ReadFrame(Text)));

            WriteFrame(Text, true, Encoding.UTF8.GetBytes(message));
            var received = Next();
            Assert.AreEqual(TransportEventKind.Text, received.Kind);
            Assert.AreEqual(message, received.Text);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Fragments_are_joined_and_a_ping_between_them_is_answered(bool managed)
        {
            Open(LinkTransports.Create(managed));
            var bytes = Encoding.UTF8.GetBytes("aébc");

            // The cut falls inside the two bytes of the accented letter.
            WriteFrame(Text, false, new[] { bytes[0], bytes[1] });
            WriteFrame(Ping, true, new byte[] { 7 });
            WriteFrame(Continuation, true, new[] { bytes[2], bytes[3], bytes[4] });

            Assert.AreEqual(new byte[] { 7 }, ReadFrame(Pong));
            Assert.AreEqual("aébc", Next().Text);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Frame_lengths_of_every_size_can_follow_each_other(bool managed)
        {
            Open(LinkTransports.Create(managed));

            // Long, then short: nothing of an earlier header may count towards a later one.
            foreach (var size in new[] { 70000, 200, 5, 300, 0, 1 })
            {
                var message = new string('x', size);
                WriteFrame(Text, true, Encoding.UTF8.GetBytes(message));
                Assert.AreEqual(message, Next().Text);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void An_oversized_message_closes_the_link(bool managed)
        {
            Open(managed ? (ILinkTransport)new LinkSocket(maxMessageBytes: 4096)
                : new TcpLinkSocket(maxMessageBytes: 4096));

            WriteFrame(Text, false, new byte[3000]);
            WriteFrame(Continuation, true, new byte[3000]);
            Assert.AreEqual(LinkClose.TooLarge, CodeOf(ReadFrame(Close)));
            WriteClose(LinkClose.TooLarge);

            var closed = Next();
            Assert.AreEqual(TransportEventKind.Closed, closed.Kind);
            Assert.AreEqual(LinkClose.TooLarge, closed.CloseCode);
            Assert.AreEqual(TransportState.Closed, link.State);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void A_close_from_the_server_is_seen_and_answered(bool managed)
        {
            Open(LinkTransports.Create(managed));

            WriteClose(LinkClose.Replaced);
            Assert.AreEqual(LinkClose.Replaced, CodeOf(ReadFrame(Close)));

            var closed = Next();
            Assert.AreEqual(TransportEventKind.Closed, closed.Kind);
            Assert.AreEqual(LinkClose.Replaced, closed.CloseCode);
            Assert.IsNull(closed.Error);
            Assert.IsFalse(link.Send("late"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Close_sends_what_is_queued_first(bool managed)
        {
            Open(LinkTransports.Create(managed));

            Assert.IsTrue(link.Send("one"));
            Assert.IsTrue(link.Send("two"));
            link.Close(LinkClose.Normal);

            Assert.AreEqual("one", Encoding.UTF8.GetString(ReadFrame(Text)));
            Assert.AreEqual("two", Encoding.UTF8.GetString(ReadFrame(Text)));
            Assert.AreEqual(LinkClose.Normal, CodeOf(ReadFrame(Close)));
            WriteClose(LinkClose.Normal);
            Assert.AreEqual(LinkClose.Normal, Next().CloseCode);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void A_dropped_connection_is_an_error_without_a_code(bool managed)
        {
            Open(LinkTransports.Create(managed));

            peer.Close();

            var closed = Next();
            Assert.AreEqual(TransportEventKind.Closed, closed.Kind);
            Assert.AreEqual(0, closed.CloseCode);
            Assert.IsNotNull(closed.Error);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void A_closed_port_fails_without_throwing(bool managed)
        {
            var address = Address;
            listener.Stop();
            link = LinkTransports.Create(managed);

            link.Connect(address);

            var closed = Next();
            Assert.AreEqual(TransportEventKind.Closed, closed.Kind);
            Assert.IsNotNull(closed.Error);
            Assert.AreEqual(TransportState.Closed, link.State);
            TransportEvent more;
            Assert.IsFalse(link.TryReceive(out more));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void A_server_that_never_answers_times_out(bool managed)
        {
            // The listener takes the TCP connection into its backlog and then says nothing.
            link = managed ? (ILinkTransport)new LinkSocket(connectTimeoutMs: 500)
                : new TcpLinkSocket(connectTimeoutMs: 500);

            link.Connect(Address);

            Assert.AreEqual(TransportEventKind.Closed, Next().Kind);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Dispose_while_connecting_returns_at_once(bool managed)
        {
            link = LinkTransports.Create(managed);
            link.Connect(Address);
            Assert.IsFalse(link.Send("too early"));

            var watch = Stopwatch.StartNew();
            link.Dispose();

            Assert.Less(watch.ElapsedMilliseconds, 2000);
            Assert.AreEqual(TransportState.Closed, link.State);
            Assert.AreEqual(TransportEventKind.Closed, Next().Kind);
        }

        private void Open(ILinkTransport transport)
        {
            link = transport;
            var accepting = listener.AcceptTcpClientAsync();
            link.Connect(Address);
            Assert.IsTrue(accepting.Wait(WaitMs), "no connection");
            peer = accepting.Result;
            peer.ReceiveTimeout = WaitMs;
            peer.SendTimeout = WaitMs;
            stream = peer.GetStream();
            Handshake();
            Assert.AreEqual(TransportEventKind.Opened, Next().Kind);
            Assert.AreEqual(TransportState.Open, link.State);
        }

        private TransportEvent Next()
        {
            var watch = Stopwatch.StartNew();
            TransportEvent next;
            while (!link.TryReceive(out next))
            {
                Assert.Less(watch.ElapsedMilliseconds, WaitMs, "no event");
                Thread.Sleep(5);
            }

            return next;
        }

        private void Handshake()
        {
            var request = new StringBuilder();
            while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                request.Append((char)Read(1)[0]);

            string key = null;
            foreach (var line in request.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                    key = line.Substring(line.IndexOf(':') + 1).Trim();
            Assert.IsNotNull(key);

            string accept;
            using (var sha = SHA1.Create())
                accept = Convert.ToBase64String(sha.ComputeHash(
                    Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var response = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n" +
                "Connection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
            stream.Write(response, 0, response.Length);
        }

        private byte[] Read(int count)
        {
            var data = new byte[count];
            var done = 0;
            while (done < count)
            {
                var got = stream.Read(data, done, count - done);
                if (got <= 0) throw new EndOfStreamException();
                done += got;
            }

            return data;
        }

        /// <summary>The next frame from the client, which must be whole, masked and of this kind.</summary>
        private byte[] ReadFrame(int opcode)
        {
            var head = Read(2);
            Assert.AreEqual(0x80 | opcode, head[0]);
            Assert.AreNotEqual(0, head[1] & 0x80, "a client frame must be masked");
            long length = head[1] & 0x7F;
            if (length >= 126)
            {
                var size = Read(length == 126 ? 2 : 8);
                length = 0;
                foreach (var b in size) length = (length << 8) | b;
            }

            var mask = Read(4);
            var payload = Read((int)length);
            for (var i = 0; i < payload.Length; i++) payload[i] ^= mask[i & 3];
            return payload;
        }

        private void WriteFrame(int opcode, bool final, byte[] payload)
        {
            var frame = new MemoryStream();
            frame.WriteByte((byte)((final ? 0x80 : 0) | opcode));
            var length = payload.Length;
            var extra = length < 126 ? 0 : length <= ushort.MaxValue ? 2 : 8;
            frame.WriteByte((byte)(extra == 0 ? length : extra == 2 ? 126 : 127));
            for (var i = extra - 1; i >= 0; i--) frame.WriteByte((byte)((long)length >> (8 * i)));
            frame.Write(payload, 0, length);
            var bytes = frame.ToArray();
            stream.Write(bytes, 0, bytes.Length);
        }

        private void WriteClose(int code)
        {
            WriteFrame(Close, true, new[] { (byte)(code >> 8), (byte)code });
        }

        private static int CodeOf(byte[] payload)
        {
            return (payload[0] << 8) | payload[1];
        }
    }
}
