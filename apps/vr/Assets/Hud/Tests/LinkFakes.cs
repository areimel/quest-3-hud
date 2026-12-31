using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;

namespace Hud.Tests
{
    /// <summary>A connection to a <see cref="FakePc"/>: what is sent is answered at once, in the queue.</summary>
    sealed class FakeTransport : ILinkTransport
    {
        readonly FakePc pc;
        readonly Queue<TransportEvent> inbox = new Queue<TransportEvent>();

        public FakeTransport(FakePc pc) { this.pc = pc; }

        public TransportState State { get; private set; }
        public Uri Uri { get; private set; }
        public int ClosedWith { get; private set; }

        public void Connect(Uri uri)
        {
            Uri = uri;
            State = TransportState.Connecting;
            pc.Dialled.Add(uri.Host);
            string trouble;
            if (pc.Trouble.TryGetValue(uri.Host, out trouble)) End(0, trouble);
            else if (!pc.Silent)
            {
                State = TransportState.Open;
                inbox.Enqueue(TransportEvent.Opened());
            }
        }

        public bool Send(string text)
        {
            if (State != TransportState.Open) return false;
            pc.Receive(this, text);
            return true;
        }

        public void Close(int closeCode)
        {
            if (State == TransportState.Closed) return;
            End(closeCode, null);
            ClosedWith = closeCode;
        }

        public bool TryReceive(out TransportEvent next)
        {
            next = inbox.Count > 0 ? inbox.Dequeue() : null;
            return next != null;
        }

        public void Dispose() { State = TransportState.Closed; }

        public void Say(string text) { inbox.Enqueue(TransportEvent.Message(text)); }

        public void End(int closeCode, string error)
        {
            State = TransportState.Closed;
            inbox.Enqueue(TransportEvent.Closed(closeCode, error));
        }
    }

    /// <summary>The PC's half of the handshake, with one secret for every mode.</summary>
    sealed class FakePc
    {
        public const string Id = "pc_ffeeddccbbaa9988";
        public const string Headset = "hs_0011223344556677";
        public const string PhoneId = "ph_ffeeddccbbaa9988";

        public byte[] Secret = LinkProof.RandomBytes(16);
        public string PcId = Id;
        /// <summary>A phone names its kind; give it <see cref="PhoneId"/> as well.</summary>
        public PeerKind Kind = PeerKind.Pc;
        /// <summary>Sent in <c>welcome</c>; null to leave it out.</summary>
        public List<string> DocKinds;
        /// <summary>Never answers the connection.</summary>
        public bool Silent;
        public bool AnswersPings = true, LiesInWelcome;
        /// <summary>Answers <c>hello</c> with this error.</summary>
        public string RefuseWith;
        public long ClockAheadMs;
        public Func<long> Clock = () => 0;

        /// <summary>By address: <see cref="RefuseWith"/> for that one alone, as when another device answers there.</summary>
        public readonly Dictionary<string, string> Refusing = new Dictionary<string, string>();
        /// <summary>By address: the error with which connecting fails.</summary>
        public readonly Dictionary<string, string> Trouble = new Dictionary<string, string>();
        public readonly List<string> Dialled = new List<string>();
        public readonly List<bool> Sockets = new List<bool>();
        public readonly List<LinkMessage> Got = new List<LinkMessage>();
        public FakeTransport Link;

        readonly byte[] nonce = LinkProof.NewNonce(), salt = LinkProof.RandomBytes(16);
        HelloMessage hello;

        public ILinkTransport Create(bool managed)
        {
            Sockets.Add(managed);
            return new FakeTransport(this);
        }

        public T Last<T>() where T : LinkMessage { return Got.OfType<T>().LastOrDefault(); }

        public void Say(LinkMessage message) { Link.Say(LinkMessages.Write(message)); }

        public void Receive(FakeTransport from, string text)
        {
            Link = from;
            LinkMessage message;
            if (LinkMessages.Read(text, out message) != LinkRead.Ok) throw new InvalidOperationException("unreadable message");
            Got.Add(message);

            if (message is HelloMessage said)
            {
                hello = said;
                string refusal;
                if (!Refusing.TryGetValue(from.Uri.Host, out refusal)) refusal = RefuseWith;
                if (refusal != null) Say(new ErrorMessage { Code = refusal, Message = "no" });
                else Say(new ChallengeMessage
                {
                    Protocol = 1, PcId = PcId, PcName = "Workshop PC", Nonce = LinkProof.Base64Url(nonce),
                    CodeSalt = hello.Mode == LinkModes.PairCode ? LinkProof.Base64Url(salt) : null,
                    Kind = Kind == PeerKind.Phone ? PeerKinds.PhoneWire : null
                });
            }
            else if (message is AuthMessage auth) Answer(auth);
            else if (message is PingMessage ping && AnswersPings)
                Say(new PongMessage { SentMs = ping.SentMs, PcMs = Clock() + ClockAheadMs });
        }

        void Answer(AuthMessage auth)
        {
            byte[] headsetNonce, proof;
            LinkProof.TryBase64Url(hello.Nonce, 32, out headsetNonce);
            LinkProof.TryBase64Url(auth.Proof, 32, out proof);
            byte[] transcript = new LinkTranscript
            {
                Mode = hello.Mode, DeviceId = hello.DeviceId, PcId = PcId, HeadsetNonce = headsetNonce,
                PcNonce = nonce, CodeSalt = salt
            }.ToBytes();
            byte[] key = LinkProof.ProofKey(Secret, headsetNonce, nonce);
            if (!LinkProof.FixedTimeEquals(proof, LinkProof.HeadsetProof(key, transcript)))
            {
                Say(new ErrorMessage { Code = LinkErrors.BadProof, Message = "no" });
                return;
            }
            Say(new WelcomeMessage
            {
                Proof = LinkProof.Base64Url(LiesInWelcome ? LinkProof.NewNonce() : LinkProof.PcProof(key, transcript)),
                Addresses = new List<string> { "192.168.1.20" }, Port = 47800, AppVersion = "0.1.0",
                DocKinds = DocKinds
            });
        }
    }

    /// <summary>Content in memory, applied as the HUD does it, with a count of the redraws.</summary>
    sealed class FakeContent : ILinkContent
    {
        public readonly AppState State = new AppState();
        public readonly ProfileStore Profiles;
        public readonly ScanCatalog Catalog = new ScanCatalog();
        public int Redraws;
        public bool DiskFull;
        public int ScanSaves;
        public bool ScanSaveFails;
        readonly SaveBatch batch = new SaveBatch();

        public FakeContent(IEnumerable<string> shipped)
        {
            Profiles = new ProfileStore(shipped, null);
            State.ActiveProfileId = Profiles.Ids[0];
            State.Normalise();
        }

        public HudContent Content
        {
            get
            {
                return new HudContent
                {
                    State = State, Profiles = Profiles.Ids.Select(id => Profiles.Get(id)).ToList(), Scans = Catalog.Entries
                };
            }
        }

        /// <summary>What reading any picture file gives; null as when it cannot be read.</summary>
        public ScanPictureInfo FilePicture;
        public readonly Dictionary<string, ScanPictureInfo> Lacking = new Dictionary<string, ScanPictureInfo>();

        public ScanPictureInfo PictureOf(ScanEntry entry)
        {
            return HudDocuments.PictureToSend(entry, _ => FilePicture, Lacking);
        }
        public bool SaveProfile(Profile profile) { return !DiskFull && Profiles.Save(profile); }
        public bool ResetProfile(string id) { return Profiles.Reset(id); }

        public bool DeleteProfile(string id)
        {
            if (!Profiles.Delete(id)) return false;
            if (State.ActiveProfileId == id) State.ActiveProfileId = Profiles.Ids[0];
            return true;
        }

        public NoteList ApplyNotes(NoteList list) { return State.Notes.Put(list.Id, list.Name, list.Lines); }
        public bool DeleteNotes(string id) { return State.Notes.RemoveById(id); }
        public void ApplyTimer(TimerState timer) { State.Timer = timer; }
        public void ApplyWeather(WeatherSettings weather) { State.Weather = weather; }

        public bool ApplyPrefs(PrefsBody prefs)
        {
            prefs.ApplyTo(State);
            if (!Profiles.Ids.Contains(prefs.ActiveProfileId)) return false;
            State.ActiveProfileId = prefs.ActiveProfileId;
            return true;
        }

        public bool ApplyScan(ScanEntry entry)
        {
            if (DiskFull) return false;
            ScanMerge merge = ScanCatalogStore.Merge(Catalog, entry);
            if (merge == null) return false;
            if (merge.Changed) batch.Add(merge.Undo, null);
            return true;
        }

        public bool DeleteScan(string id)
        {
            ScanEntry entry = Catalog.Find(id);
            if (entry == null) return true;
            int at = Catalog.Entries.IndexOf(entry);
            Catalog.Remove(id);
            batch.Add(() => Catalog.Entries.Insert(at, entry), null);
            return true;
        }

        public bool EndMessage()
        {
            Redraws++;
            return batch.Commit(() =>
            {
                ScanSaves++;
                return !ScanSaveFails;
            });
        }
    }
}
