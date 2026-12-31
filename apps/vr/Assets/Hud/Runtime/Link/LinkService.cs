using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The links to the paired PC and phone (docs/companion/protocol.md), and the place where the parts
    /// meet. Each <see cref="LinkPeer"/> is what the settings pages and pair mode talk to,
    /// <see cref="LinkHub"/> keeps both in step, and <see cref="LinkPictures"/> moves the PC's pictures.
    /// All of it runs on the main thread; only the sockets have their own.
    /// </summary>
    public sealed class LinkService : IHudService, IDisposable
    {
        const long SaveIntervalMs = 2000;
        const long SaveRetryMs = 10000;

        readonly HudApp app;
        readonly ILinkFiles files;
        readonly CatalogService catalog;
        readonly LinkContent content;
        readonly LinkEdits edits;
        readonly LinkHub hub;
        readonly PictureQueue pictureQueue;
        readonly LinkPictures pictures;
        /// <summary>Runs only forward, unlike the wall clock.</summary>
        readonly System.Diagnostics.Stopwatch forward = System.Diagnostics.Stopwatch.StartNew();

        bool paused, disposed, scanDeleted;
        long saveAtMs;

        /// <param name="services">Holding the services this one builds on.</param>
        public LinkService(HudApp app, HudServices services, LinkParts parts)
        {
            this.app = app;
            files = parts.Files;
            catalog = services.Get<CatalogService>();
            content = new LinkContent(app, catalog, services.Get<WeatherService>());

            PairingRecord pcRecord = files.LoadPairing(PeerKind.Pc);
            PairingRecord phoneRecord = files.LoadPairing(PeerKind.Phone);
            SyncIndex index;
            StoredIndex stored = files.LoadIndex(out index);
            // A new index comes with a new device id, but the peers know this headset by the old one.
            PairingRecord known = pcRecord ?? phoneRecord;
            if (stored != StoredIndex.Read && known != null) index.DeviceId = known.DeviceId;
            // A file from before this was kept: its offset counts as the PC's if a PC is paired.
            index.PcMeasured ??= stored == StoredIndex.Read && pcRecord != null;
            ShippedProfiles shipped = HudStorage.LoadShippedProfiles();
            edits = new LinkEdits(index, stored, files.StateWasLost, shipped, () => content.Content);
            hub = new LinkHub(edits, content, shipped, text => Debug.Log("[HUD] Link: " + text));
            pictureQueue = new PictureQueue(files.LoadLacking());
            content.Lacking = pictureQueue.Lacking;
            pictures = new LinkPictures(catalog, pictureQueue, id => hub.PictureStored(id, HudTime.Now.UtcMs));

            var pc = new LinkConnection(parts, PeerKind.Pc, pcRecord, index.DeviceId,
                new LinkScanServer(app, services.Get<DescriberService>()));
            var phone = new LinkConnection(parts, PeerKind.Phone, phoneRecord, index.DeviceId, null);
            // A phone is told link time only when it is the PC's: its own it would only measure again.
            phone.LinkMs = utcMs => hub.ClockSource == PeerKind.Pc ? edits.LinkTime(utcMs) : (long?)null;
            hub.LinkTimeMoved += phone.PingSoon;
            Pc = new LinkPeer(PeerKind.Pc, pc, hub.Pc);
            Phone = new PhoneLink(phone, hub.Phone);

            hub.Pc.PicturesWanted += ids => pictureQueue.Upload(ids);
            hub.Pc.PictureMissing += (id, info) => pictureQueue.Download(id, info);
            Pc.Opening += SetAuthority;
            Phone.Opening += SetAuthority;
            Pc.Connected += PicturesUp;
            Pc.Disconnected += pictures.LinkDown;
            pc.UnpairedByPeer += Unpaired;
            phone.UnpairedByPeer += Unpaired;
            app.StateMarked += edits.MarkState;
            app.Profiles.Changed += edits.MarkProfiles;
            app.PauseChanged += PauseChanged;
            catalog.EntryChanged += EntryChanged;

            Pc.Start();
            Phone.Start();
        }

        public LinkPeer Pc { get; }

        /// <summary>Never null, also when no phone is paired.</summary>
        public PhoneLink Phone { get; }

        // ---- The PC, as asked for before there were phones: see LinkPeer

        public event Action Changed
        {
            add { Pc.Changed += value; }
            remove { Pc.Changed -= value; }
        }

        public LinkStatus State { get { return Pc.State; } }
        public string Reason { get { return Pc.Reason; } }
        public string PcName { get { return Pc.Name; } }
        public long LastSyncUtcMs { get { return Pc.LastSyncUtcMs; } }
        public bool UsesFallbackSocket { get { return Pc.UsesFallbackSocket; } }
        public PairStatus Status() { return Pc.Status(); }
        public void Pair(string qrText) { Pc.Pair(qrText); }
        public void PairWithCode(string address, int port, string code) { Pc.PairWithCode(address, port, code); }
        public void Abort() { Pc.Abort(); }
        public void Forget() { Pc.Forget(); }
        public void Reconnect() { Pc.Reconnect(); }

        // ---- Wiring

        /// <summary>The PC sets link time while one is paired, otherwise the phone: <see cref="LinkHub.ClockSource"/>.</summary>
        void SetAuthority() { hub.Authority = Pc.IsPaired ? PeerKind.Pc : PeerKind.Phone; }

        void PicturesUp()
        {
            PairingRecord pc = Pc.Record;
            byte[] secret;
            if (pc.TryGetSecret(out secret)) pictures.LinkUp(pc.Addresses[0], pc.Port, pc.DeviceId, secret);
        }

        void Unpaired(string name) { app.Alerts.Notify("Unpaired by " + name); }

        /// <summary>
        /// A change from a peer is marked too: its revision is stored right after, so comparing finds
        /// nothing new.
        /// </summary>
        void EntryChanged(string scanId, bool deleted, bool remote)
        {
            content.ForgetPicture(scanId);
            edits.MarkScan(scanId);
            // Taken on the next tick, not from here: this may be raised while the PC's documents are applied.
            if (deleted && !remote) scanDeleted = true;
        }

        public void Tick(HudTime now)
        {
            if (paused || disposed) return;
            long nowMs = forward.ElapsedMilliseconds;
            // In this order a phone hears of a new link time before the timer restamped for it.
            SetAuthority();
            Pc.TickConnection(nowMs, now.UtcMs);
            Phone.TickConnection(nowMs, now.UtcMs);
            hub.Tick(nowMs, now.UtcMs);
            Pc.TickSync(nowMs, now.UtcMs);
            Phone.TickSync(nowMs, now.UtcMs);
            pictures.Tick(edits.LinkTime(now.UtcMs));
            if (scanDeleted)
            {
                scanDeleted = false;
                hub.TakeEdits(now.UtcMs);
            }
            // A kill before the index holds a delete would have a peer send the document back.
            if (edits.TombstoneUnsaved && !app.HasUnsavedChanges)
            {
                edits.TombstoneUnsaved = false;     // once: a failed save is retried like any other
                saveAtMs = nowMs;
            }
            if (nowMs >= saveAtMs) saveAtMs = nowMs + (Save() ? SaveIntervalMs : SaveRetryMs);
            Pc.ShowChanges();
            Phone.ShowChanges();
        }

        /// <summary>
        /// Saves the revisions, but never ahead of the content: after a crash, new revisions beside old
        /// content would overwrite the peers'.
        /// </summary>
        bool Save()
        {
            bool ok = true;
            if (edits.Built && edits.Unsaved && !app.HasUnsavedChanges)
            {
                ok = files.SaveIndex(edits.Index);
                edits.Unsaved = !ok;
            }
            if (pictureQueue.Unsaved)
            {
                bool saved = files.SaveLacking(pictureQueue.Lacking);
                pictureQueue.Unsaved = !saved;
                ok &= saved;
            }
            if (!ok) Debug.LogWarning("[HUD] Link: the sync state could not be saved.");
            return ok;
        }

        void PauseChanged(bool nowPaused)
        {
            if (nowPaused == paused || disposed) return;
            paused = nowPaused;
            if (!paused)
            {
                Pc.Start();
                Phone.Start();
                return;
            }
            hub.TakeEdits(HudTime.Now.UtcMs);
            Pc.Stop();
            Phone.Stop();
            Save();
        }

        /// <summary>HudApp has saved its content just before.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            app.StateMarked -= edits.MarkState;
            app.Profiles.Changed -= edits.MarkProfiles;
            app.PauseChanged -= PauseChanged;
            catalog.EntryChanged -= EntryChanged;
            hub.TakeEdits(HudTime.Now.UtcMs);
            Pc.Drop();
            Phone.Drop();
            pictures.LinkDown();    // Drop raises no Disconnected
            Save();
        }
    }
}
