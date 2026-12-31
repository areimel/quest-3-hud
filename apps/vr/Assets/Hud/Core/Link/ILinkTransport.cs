using System;

namespace Hud.Core
{
    public enum TransportState { Idle, Connecting, Open, Closing, Closed }

    public enum TransportEventKind { Opened, Text, Closed }

    /// <summary>Something that happened on a connection, read with <see cref="ILinkTransport.TryReceive"/>.</summary>
    public sealed class TransportEvent
    {
        public TransportEventKind Kind { get; set; }

        /// <summary>A whole message, for <see cref="TransportEventKind.Text"/>. It may hold private content.</summary>
        public string Text { get; set; }

        /// <summary>When a text message came in (UTC ms), stamped by the thread that read it.</summary>
        public long ReceivedMs { get; set; }

        /// <summary>For <see cref="TransportEventKind.Closed"/>; 0 when there was no close frame.</summary>
        public int CloseCode { get; set; }

        /// <summary>Why it failed, for the log, without content or secrets; null after a clean close.</summary>
        public string Error { get; set; }

        public static TransportEvent Opened() { return new TransportEvent { Kind = TransportEventKind.Opened }; }

        public static TransportEvent Message(string text)
        {
            return new TransportEvent
            {
                Kind = TransportEventKind.Text, Text = text,
                ReceivedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }

        public static TransportEvent Closed(int closeCode, string error = null)
        {
            return new TransportEvent { Kind = TransportEventKind.Closed, CloseCode = closeCode, Error = error };
        }
    }

    /// <summary>
    /// One text WebSocket connection. No call blocks or calls back: whatever happens is queued and the
    /// owner polls for it, so the caller need not know which thread does the work. An instance connects
    /// once; reconnecting takes a new one.
    ///
    /// An implementation delivers events in order and ends every connection attempt with exactly one
    /// <see cref="TransportEventKind.Closed"/>. It joins fragments, and closes with
    /// <see cref="LinkClose.TooLarge"/> a message over <see cref="LinkProtocol.MaxMessageBytes"/>.
    /// </summary>
    public interface ILinkTransport : IDisposable
    {
        TransportState State { get; }

        /// <summary>Starts connecting and returns at once.</summary>
        void Connect(Uri uri);

        /// <summary>Queues one message. False, and nothing is queued, unless the state is Open.</summary>
        bool Send(string text);

        /// <summary>Sends what is queued, then closes with <paramref name="closeCode"/>.</summary>
        void Close(int closeCode);

        bool TryReceive(out TransportEvent next);
    }
}
