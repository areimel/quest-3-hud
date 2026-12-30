using System.IO;
using System.Text;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Receives a reply up to a size limit and aborts the request beyond it, so that a faulty or
    /// hostile server cannot fill the headset's memory.
    /// </summary>
    public sealed class CappedDownload : DownloadHandlerScript
    {
        readonly int maxBytes;
        readonly MemoryStream received = new MemoryStream();

        public CappedDownload(int maxBytes) : base(new byte[8192])
        {
            this.maxBytes = maxBytes;
        }

        /// <summary>True when the reply was larger than the limit and the request was aborted.</summary>
        public bool Overflowed { get; private set; }

        /// <summary>The reply as UTF-8 text; empty when it was too large.</summary>
        public string Text
        {
            get { return Overflowed ? "" : Encoding.UTF8.GetString(received.GetBuffer(), 0, (int)received.Length); }
        }

        /// <summary>A copy of the reply; null when it was too large.</summary>
        public byte[] Bytes { get { return Overflowed ? null : received.ToArray(); } }

        // Returning false aborts the request.
        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            if (data == null || dataLength <= 0) return true;
            if (received.Length + dataLength > maxBytes)
            {
                Overflowed = true;
                return false;
            }
            received.Write(data, 0, dataLength);
            return true;
        }
    }
}
