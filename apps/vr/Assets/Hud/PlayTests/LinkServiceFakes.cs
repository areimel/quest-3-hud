using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>The link's files in memory: a headset that has never synced, with one record per kind.</summary>
    sealed class MemoryLinkFiles : ILinkFiles
    {
        /// <summary>The PC's record.</summary>
        public PairingRecord Pairing { get; set; }
        public PairingRecord PhonePairing { get; set; }
        public SyncIndex Index;
        /// <summary>What an earlier run saved; null for none.</summary>
        public SyncIndex Stored;

        public bool StateWasLost { get { return false; } }

        public PairingRecord LoadPairing(PeerKind kind) { return kind == PeerKind.Phone ? PhonePairing : Pairing; }

        public bool SavePairing(PeerKind kind, PairingRecord record)
        {
            if (kind == PeerKind.Phone) PhonePairing = record;
            else Pairing = record;
            return true;
        }

        public bool DeletePairing(PeerKind kind) { return SavePairing(kind, null); }

        public StoredIndex LoadIndex(out SyncIndex index)
        {
            if (Stored != null)
            {
                index = Stored;
                return StoredIndex.Read;
            }
            index = new SyncIndex();
            index.Normalise();
            return StoredIndex.Missing;
        }

        public bool SaveIndex(SyncIndex index) { Index = index; return true; }
        public Dictionary<string, ScanPictureInfo> LoadLacking() { return null; }
        public bool SaveLacking(Dictionary<string, ScanPictureInfo> lacking) { return true; }
    }

    /// <summary>A PC or phone and the connection to it in one. It holds exactly what the headset does.</summary>
    sealed class FakeServer : ILinkTransport
    {
        public const string PcId = "pc_ffeeddccbbaa9988", PhoneId = "ph_ffeeddccbbaa9988";
        public const string Headset = "hs_0011223344556677";

        public readonly PeerKind Kind;
        public readonly string Id, Name;
        public readonly int Port;
        /// <summary>The key material in every mode: the device secret, or a QR code's secret.</summary>
        public byte[] Secret = LinkProof.RandomBytes(LinkProtocol.DeviceSecretBytes);
        public List<string> DocKinds;
        /// <summary>Nothing listens: connecting fails.</summary>
        public bool Off;
        /// <summary>Links, but never sends its manifest, so there is no sync.</summary>
        public bool Mute;
        public readonly List<LinkMessage> Got = new List<LinkMessage>();
        readonly byte[] nonce = LinkProof.NewNonce();
        readonly Queue<TransportEvent> inbox = new Queue<TransportEvent>();
        HelloMessage hello;
        int seq;

        FakeServer(PeerKind kind, string id, string name, int port)
        {
            Kind = kind;
            Id = id;
            Name = name;
            Port = port;
        }

        public static FakeServer Pc() { return new FakeServer(PeerKind.Pc, PcId, "Workshop PC", 1); }

        public static FakeServer Phone()
        {
            return new FakeServer(PeerKind.Phone, PhoneId, "Pocket phone", 2)
                { DocKinds = new List<string>(PeerKinds.PhoneDocumentKinds) };
        }

        public static FakeServer OtherPhone()
        {
            return new FakeServer(PeerKind.Phone, "ph_0123456789abcdef", "New phone", 3)
                { DocKinds = new List<string>(PeerKinds.PhoneDocumentKinds) };
        }

        /// <summary>What a headset that has paired with this one keeps.</summary>
        public PairingRecord Record()
        {
            return new PairingRecord
            {
                PcId = Id, PcName = Name, Addresses = new List<string> { "127.0.0.1" }, Port = Port,
                Secret = LinkProof.Base64Url(Secret), DeviceId = Headset
            };
        }

        public TransportState State { get; private set; }

        public void Connect(Uri uri)
        {
            inbox.Clear();
            if (Off)
            {
                State = TransportState.Closed;
                inbox.Enqueue(TransportEvent.Closed(0, "SocketException ConnectionRefused"));
                return;
            }
            State = TransportState.Open;
            inbox.Enqueue(TransportEvent.Opened());
        }

        public void Close(int closeCode) { State = TransportState.Closed; }
        public void Dispose() { State = TransportState.Closed; }

        /// <summary>The network breaks the link.</summary>
        public void Break()
        {
            State = TransportState.Closed;
            inbox.Enqueue(TransportEvent.Closed(1006));
        }

        public bool TryReceive(out TransportEvent next)
        {
            next = inbox.Count > 0 ? inbox.Dequeue() : null;
            return next != null;
        }

        /// <summary>Wire text as it is.</summary>
        public void Say(string text) { inbox.Enqueue(TransportEvent.Message(text)); }

        void Say(LinkMessage message) { Say(LinkMessages.Write(message)); }

        public bool Send(string text)
        {
            if (State != TransportState.Open) return false;
            LinkMessage message;
            if (LinkMessages.Read(text, out message) != LinkRead.Ok) throw new InvalidOperationException("unreadable");
            Got.Add(message);
            switch (message)
            {
                case HelloMessage said:
                    hello = said;
                    Say(new ChallengeMessage
                    {
                        Protocol = 1, PcId = Id, PcName = Name, Nonce = LinkProof.Base64Url(nonce),
                        Kind = Kind == PeerKind.Phone ? PeerKinds.PhoneWire : null
                    });
                    break;
                case AuthMessage _:
                    Welcome();
                    break;
                case PingMessage ping:
                    Say(new PongMessage { SentMs = ping.SentMs, PcMs = ping.SentMs });
                    break;
                case ManifestMessage manifest:
                    if (Mute) break;
                    Say(new ManifestMessage { Docs = manifest.Docs });
                    Say(new DoneMessage());
                    break;
                case DocsMessage docs:
                    Say(new AckMessage { Seq = docs.Seq });
                    break;
            }
            return true;
        }

        void Welcome()
        {
            byte[] theirs;
            LinkProof.TryBase64Url(hello.Nonce, LinkProtocol.NonceBytes, out theirs);
            byte[] transcript = new LinkTranscript
            {
                Mode = hello.Mode, DeviceId = hello.DeviceId, PcId = Id, HeadsetNonce = theirs, PcNonce = nonce
            }.ToBytes();
            byte[] key = LinkProof.ProofKey(Secret, theirs, nonce);
            Say(new WelcomeMessage
            {
                Proof = LinkProof.Base64Url(LinkProof.PcProof(key, transcript)),
                Addresses = new List<string> { "127.0.0.1" }, Port = Port, AppVersion = "0", DocKinds = DocKinds
            });
        }

        public void SayDocs(params LinkDocument[] docs)
        {
            Say(new DocsMessage { Seq = ++seq, Docs = docs.ToList() });
        }

        public bool Acknowledged { get { return Got.OfType<AckMessage>().Any(ack => ack.Seq == seq); } }

        public IEnumerable<LinkDocument> SentDocs { get { return Got.OfType<DocsMessage>().SelectMany(m => m.Docs); } }
    }

    /// <summary>One socket for a service with two peers: the port it connects to says which answers.</summary>
    sealed class Switchboard : ILinkTransport
    {
        readonly FakeServer[] servers;
        FakeServer chosen;

        public Switchboard(params FakeServer[] servers) { this.servers = servers; }

        public TransportState State { get { return chosen != null ? chosen.State : TransportState.Closed; } }

        public void Connect(Uri uri)
        {
            chosen = servers.First(server => server.Port == uri.Port);
            chosen.Connect(uri);
        }

        public bool Send(string text) { return chosen != null && chosen.Send(text); }

        public bool TryReceive(out TransportEvent next)
        {
            next = null;
            return chosen != null && chosen.TryReceive(out next);
        }

        public void Close(int closeCode) { chosen?.Close(closeCode); }
        public void Dispose() { chosen?.Dispose(); }
    }

    /// <summary>Running a link service of the test's own in the real scene.</summary>
    static class LinkTestRun
    {
        const float TimeoutSeconds = 5f;

        public static IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;

            HudApp app = HudApp.Instance;
            Assert.IsNotNull(app);
            Assume.That(app.Link.Pc.State, Is.EqualTo(LinkStatus.Unpaired), "the developer's own data is paired");
            Assume.That(app.Link.Phone.State, Is.EqualTo(LinkStatus.Unpaired), "the developer's own data is paired");
        }

        public static IEnumerator Until(LinkService link, Func<bool> done, string what)
        {
            float end = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, end, "Waiting for " + what);
                link.Tick(HudTime.Now);
                yield return null;
            }
        }
    }
}
