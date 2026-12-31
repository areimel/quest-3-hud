using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Hud.Core
{
    /// <summary>The values of <c>mode</c> in <c>hello</c>.</summary>
    public static class LinkModes
    {
        public const string PairQr = "pair-qr";
        public const string PairCode = "pair-code";
        public const string Resume = "resume";
    }

    /// <summary>What both sides sign: everything said before the proofs (protocol 4.2).</summary>
    public sealed class LinkTranscript
    {
        public int ProtocolMin { get; set; } = LinkProtocol.MinVersion;
        public int ProtocolMax { get; set; } = LinkProtocol.Version;
        public int Protocol { get; set; } = LinkProtocol.Version;
        public string Mode { get; set; } = "";
        public string DeviceId { get; set; } = "";
        public string PcId { get; set; } = "";
        public byte[] HeadsetNonce { get; set; }
        public byte[] PcNonce { get; set; }

        /// <summary>Used only in <see cref="LinkModes.PairCode"/>; ignored in the other modes.</summary>
        public byte[] CodeSalt { get; set; }

        public byte[] ToBytes()
        {
            return LinkProof.Prefixed(
                LinkProof.Utf8("q3hud-link/1"), LinkProof.Number(ProtocolMin), LinkProof.Number(ProtocolMax),
                LinkProof.Number(Protocol), LinkProof.Utf8(Mode), LinkProof.Utf8(DeviceId), LinkProof.Utf8(PcId),
                HeadsetNonce, PcNonce, Mode == LinkModes.PairCode ? CodeSalt : new byte[0]);
        }
    }

    /// <summary>The headers of one signed picture request (protocol 2.3).</summary>
    public sealed class SignedRequest
    {
        public const string DeviceHeader = "X-Q3Hud-Device";
        public const string TimeHeader = "X-Q3Hud-Time";
        public const string NonceHeader = "X-Q3Hud-Nonce";
        public const string SignatureHeader = "X-Q3Hud-Signature";

        public string Device { get; set; } = "";
        public string Time { get; set; } = "";
        public string Nonce { get; set; } = "";
        public string Signature { get; set; } = "";
    }

    /// <summary>
    /// The cryptography of the link (protocol sections 2.3 and 4). Nothing here puts a secret, key,
    /// proof or nonce into a message or a log.
    /// </summary>
    public static class LinkProof
    {
        public const string HeadsetPrefix = "hs_";
        public const string PcPrefix = "pc_";
        public const string PhonePrefix = "ph_";
        public const string DescriberKeyPrefix = "q3h_";

        // ---- Encoding

        public static byte[] Utf8(string text) { return Encoding.UTF8.GetBytes(text ?? ""); }

        public static byte[] Number(long value) { return Utf8(value.ToString(CultureInfo.InvariantCulture)); }

        public static string Hex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        public static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>Unpadded base64url that decodes to exactly <paramref name="length"/> bytes.</summary>
        public static bool TryBase64Url(string text, int length, out byte[] bytes)
        {
            bytes = null;
            if (text == null || length < 0 || text.Length != (length * 4 + 2) / 3) return false;
            foreach (char c in text)
                if (!(c >= 'A' && c <= 'Z') && !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_')
                    return false;
            string padded = text.Replace('-', '+').Replace('_', '/') + new string('=', (4 - text.Length % 4) % 4);
            byte[] decoded;
            try { decoded = Convert.FromBase64String(padded); }
            catch (FormatException) { return false; }
            if (decoded.Length != length) return false;
            bytes = decoded;
            return true;
        }

        /// <summary>Each part preceded by its length as a big-endian uint16, all joined.</summary>
        public static byte[] Prefixed(params byte[][] parts)
        {
            using (var joined = new MemoryStream())
            {
                foreach (byte[] part in parts)
                {
                    if (part == null) throw new ArgumentException("A part of a signed message is missing.");
                    if (part.Length > ushort.MaxValue) throw new ArgumentException("A part of a signed message is too long.");
                    joined.WriteByte((byte)(part.Length >> 8));
                    joined.WriteByte((byte)part.Length);
                    joined.Write(part, 0, part.Length);
                }
                return joined.ToArray();
            }
        }

        // ---- Randomness and ids

        public static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (var generator = RandomNumberGenerator.Create()) generator.GetBytes(bytes);
            return bytes;
        }

        public static byte[] NewNonce() { return RandomBytes(LinkProtocol.NonceBytes); }

        public static string NewDeviceId(string prefix) { return prefix + Hex(RandomBytes(8)); }

        public static bool IsDeviceId(string id, string prefix)
        {
            if (id == null || id.Length != prefix.Length + 16 || !id.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            for (int i = prefix.Length; i < id.Length; i++)
                if (!(id[i] >= '0' && id[i] <= '9') && !(id[i] >= 'a' && id[i] <= 'f')) return false;
            return true;
        }

        // ---- Primitives

        public static byte[] Sha256(byte[] data)
        {
            using (var sha = new SHA256Managed()) return sha.ComputeHash(data);
        }

        public static byte[] Hmac(byte[] key, byte[] data)
        {
            using (var hmac = new HMACSHA256(key)) return hmac.ComputeHash(data);
        }

        /// <summary>HKDF-SHA256 (RFC 5869) with a 32-byte output, which is two HMACs.</summary>
        public static byte[] Derive(byte[] ikm, byte[] salt, byte[] info)
        {
            var block = new byte[info.Length + 1];
            Buffer.BlockCopy(info, 0, block, 0, info.Length);
            block[info.Length] = 1;
            return Hmac(Hmac(salt, ikm), block);
        }

        public static byte[] Derive(byte[] ikm, byte[] salt, string info)
        {
            return Derive(ikm, salt, Encoding.ASCII.GetBytes(info));
        }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            return a != null && b != null && CryptographicOperations.FixedTimeEquals(a, b);
        }

        // ---- Handshake

        /// <summary>The key material of a typed code. Slow on purpose: call it off the main thread.</summary>
        public static byte[] CodeKey(string normalisedCode, byte[] codeSalt)
        {
            using (var pbkdf2 = new Rfc2898DeriveBytes(Encoding.ASCII.GetBytes(normalisedCode), codeSalt,
                LinkProtocol.CodeIterations, HashAlgorithmName.SHA256))
                return pbkdf2.GetBytes(32);
        }

        static byte[] NonceSalt(byte[] headsetNonce, byte[] pcNonce)
        {
            var salt = new byte[headsetNonce.Length + pcNonce.Length];
            Buffer.BlockCopy(headsetNonce, 0, salt, 0, headsetNonce.Length);
            Buffer.BlockCopy(pcNonce, 0, salt, headsetNonce.Length, pcNonce.Length);
            return salt;
        }

        /// <param name="ikm">The pairing secret, the code key or the device secret, by mode.</param>
        public static byte[] ProofKey(byte[] ikm, byte[] headsetNonce, byte[] pcNonce)
        {
            return Derive(ikm, NonceSalt(headsetNonce, pcNonce), "q3hud/1 proof");
        }

        public static byte[] HeadsetProof(byte[] proofKey, byte[] transcript)
        {
            return Hmac(proofKey, Join(Prefixed(Utf8("headset")), transcript));
        }

        public static byte[] PcProof(byte[] proofKey, byte[] transcript)
        {
            return Hmac(proofKey, Join(Prefixed(Utf8("pc")), transcript));
        }

        static byte[] Join(byte[] a, byte[] b)
        {
            var joined = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, joined, 0, a.Length);
            Buffer.BlockCopy(b, 0, joined, a.Length, b.Length);
            return joined;
        }

        // ---- Keys

        /// <summary>The long-term secret of a new pairing. A resume keeps the one it has.</summary>
        public static byte[] DeviceSecret(byte[] ikm, byte[] headsetNonce, byte[] pcNonce)
        {
            return Derive(ikm, NonceSalt(headsetNonce, pcNonce), "q3hud/1 device-secret");
        }

        /// <summary>The Bearer key of the scan server. It does not reveal the device secret.</summary>
        public static string DescriberKey(byte[] deviceSecret)
        {
            return DescriberKeyPrefix + Base64Url(Derive(deviceSecret, new byte[32], "q3hud/1 describer-key"));
        }

        /// <summary>Signs picture requests and is never sent.</summary>
        public static byte[] HttpKey(byte[] deviceSecret)
        {
            return Derive(deviceSecret, new byte[32], "q3hud/1 http-auth");
        }

        // ---- Picture requests

        public static byte[] HttpMessage(string method, string path, string deviceId, long timeMs, byte[] nonce, byte[] body)
        {
            return Prefixed(Utf8("q3hud-http/1"), Utf8(method), Utf8(path), Utf8(deviceId), Number(timeMs),
                nonce, Sha256(body ?? new byte[0]));
        }

        /// <summary>Headers for one request, with a fresh nonce.</summary>
        /// <param name="path">As in the request line, with no query string.</param>
        /// <param name="linkNow">The headset clock plus the clock offset.</param>
        /// <param name="body">The picture for PUT; null for GET.</param>
        public static SignedRequest SignRequest(byte[] httpKey, string method, string path, string deviceId,
            long linkNow, byte[] body)
        {
            byte[] nonce = RandomBytes(LinkProtocol.HttpNonceBytes);
            return new SignedRequest
            {
                Device = deviceId,
                Time = linkNow.ToString(CultureInfo.InvariantCulture),
                Nonce = Base64Url(nonce),
                Signature = Base64Url(Hmac(httpKey, HttpMessage(method, path, deviceId, linkNow, nonce, body)))
            };
        }
    }
}
