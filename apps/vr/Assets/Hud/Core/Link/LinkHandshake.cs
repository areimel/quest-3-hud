using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hud.Core
{
    /// <summary>What the headset proves itself with. It holds a secret: never log it.</summary>
    public sealed class LinkCredentials
    {
        /// <summary>One of <see cref="LinkModes"/>.</summary>
        public string Mode { get; set; } = "";
        public string DeviceId { get; set; } = "";

        /// <summary>The PC or phone that must answer; empty when pairing with a typed code.</summary>
        public string PcId { get; set; } = "";

        /// <summary>The kind of peer this link is for.</summary>
        public PeerKind Peer { get; set; }

        /// <summary>The pairing secret of a QR code or the device secret; null with a typed code.</summary>
        public byte[] Secret { get; set; }

        /// <summary>The normalised typed code, or null.</summary>
        public string Code { get; set; }
    }

    /// <summary>A PC or phone that has proved itself. It holds the device secret: never log it.</summary>
    public sealed class LinkWelcome
    {
        public string PcId { get; set; } = "";
        public string PcName { get; set; } = "";
        /// <summary>The address and port the link is using.</summary>
        public string Address { get; set; } = "";
        public int Port { get; set; }
        /// <summary>The PC's present addresses, best first.</summary>
        public List<string> Addresses { get; set; } = new List<string>();
        public byte[] DeviceSecret { get; set; }
        public PeerKind Peer { get; set; }
        /// <summary>The document kinds it says it holds; null for all.</summary>
        public List<string> DocKinds { get; set; }
    }

    /// <summary>The headset's half of the handshake (protocol section 4), without sockets or time.</summary>
    public sealed class LinkHandshake
    {
        readonly LinkCredentials who;
        readonly Func<string, byte[], Task<byte[]>> codeKey;
        readonly byte[] nonce;
        LinkTranscript transcript;
        Task<byte[]> keyMaterial;
        byte[] proofKey;
        string pcName = "";

        /// <param name="codeKey">Turns a typed code and salt into key material; null for the real, slow one.</param>
        /// <param name="nonce">Only for tests; null for a fresh random one.</param>
        public LinkHandshake(LinkCredentials who, Func<string, byte[], Task<byte[]>> codeKey = null, byte[] nonce = null)
        {
            this.who = who;
            this.codeKey = codeKey ?? DeriveCodeKey;
            this.nonce = nonce ?? LinkProof.NewNonce();
        }

        public string Mode { get { return who.Mode; } }

        public PeerKind Peer { get { return who.Peer; } }

        static Task<byte[]> DeriveCodeKey(string code, byte[] salt)
        {
            return Task.Run(() => LinkProof.CodeKey(code, salt));
        }

        public HelloMessage Hello(string deviceName, string appVersion)
        {
            return new HelloMessage
            {
                Mode = who.Mode,
                DeviceId = who.DeviceId,
                DeviceName = LineText.Flat(deviceName, LinkProtocol.MaxDeviceNameLength),
                AppVersion = LineText.Flat(appVersion, LinkProtocol.MaxDeviceNameLength),
                Nonce = LinkProof.Base64Url(nonce)
            };
        }

        /// <summary>Checks who answered and starts making the key. Null when all is well.</summary>
        public LinkEnd OnChallenge(ChallengeMessage challenge)
        {
            if (challenge.Protocol < LinkProtocol.MinVersion || challenge.Protocol > LinkProtocol.Version)
                return LinkEnd.Failed(LinkErrors.BadMessage, who.Peer);
            // The id decides the kind, not the kind field: the proofs cover the id.
            PeerKind answered;
            if (!string.IsNullOrEmpty(who.PcId))
            {
                if (!string.Equals(who.PcId, challenge.PcId, StringComparison.Ordinal)) return LinkEnd.WrongPc(who.Peer);
            }
            else if (PeerKinds.TryOfId(challenge.PcId, out answered) && answered != who.Peer)
                return LinkEnd.WrongKind(who.Peer);

            byte[] pcNonce, salt = null;
            if (!LinkProof.TryBase64Url(challenge.Nonce, LinkProtocol.NonceBytes, out pcNonce))
                return LinkEnd.Failed(LinkErrors.BadMessage, who.Peer);
            bool typed = who.Mode == LinkModes.PairCode;
            if (typed && !LinkProof.TryBase64Url(challenge.CodeSalt, LinkProtocol.CodeSaltBytes, out salt))
                return LinkEnd.Failed(LinkErrors.BadMessage, who.Peer);

            pcName = challenge.PcName ?? "";
            transcript = new LinkTranscript
            {
                Protocol = challenge.Protocol,
                Mode = who.Mode,
                DeviceId = who.DeviceId,
                PcId = challenge.PcId,
                HeadsetNonce = nonce,
                PcNonce = pcNonce,
                CodeSalt = salt
            };
            keyMaterial = typed ? codeKey(who.Code, salt) : Task.FromResult(who.Secret);
            return null;
        }

        /// <summary>
        /// Ask after <see cref="OnChallenge"/> until it gives a message or an end; a typed code's key takes
        /// a while to make.
        /// </summary>
        public AuthMessage TryAuth(out LinkEnd end)
        {
            end = null;
            if (keyMaterial == null || !keyMaterial.IsCompleted) return null;
            if (keyMaterial.Status != TaskStatus.RanToCompletion || keyMaterial.Result == null)
            {
                end = LinkEnd.Failed(LinkErrors.Internal, who.Peer);
                return null;
            }
            proofKey = LinkProof.ProofKey(keyMaterial.Result, transcript.HeadsetNonce, transcript.PcNonce);
            return new AuthMessage
            {
                Proof = LinkProof.Base64Url(LinkProof.HeadsetProof(proofKey, transcript.ToBytes()))
            };
        }

        /// <summary>The proven PC, or null when its proof is wrong.</summary>
        public LinkWelcome OnWelcome(WelcomeMessage message)
        {
            byte[] proof;
            if (proofKey == null || !LinkProof.TryBase64Url(message.Proof, LinkProtocol.ProofBytes, out proof)
                || !LinkProof.FixedTimeEquals(proof, LinkProof.PcProof(proofKey, transcript.ToBytes())))
                return null;

            byte[] material = keyMaterial.Result;
            return new LinkWelcome
            {
                PcId = transcript.PcId,
                PcName = pcName,
                Addresses = new List<string>(message.Addresses),
                Port = message.Port,
                Peer = who.Peer,
                DocKinds = message.DocKinds == null ? null : new List<string>(message.DocKinds),
                DeviceSecret = who.Mode == LinkModes.Resume
                    ? material : LinkProof.DeviceSecret(material, transcript.HeadsetNonce, transcript.PcNonce)
            };
        }
    }
}
