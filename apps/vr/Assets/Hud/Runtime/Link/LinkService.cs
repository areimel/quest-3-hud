using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The link to the paired PC (docs/companion/protocol.md): what the settings page and pair mode talk
    /// to, and the place where the parts meet. <see cref="LinkConnection"/> pairs and connects,
    /// <see cref="LinkSync"/> syncs, <see cref="LinkPictures"/> moves pictures. All of it runs on the main
    /// thread; only the socket has its own.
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
        readonly LinkSync sync;
        readonly LinkConnection connection;
        readonly PictureQueue pictureQueue;
        readonly LinkPictures pictures;
        /// <summary>Runs only forward, unlike the wall clock.</summary>
        readonly System.Diagnostics.Stopwatch forward = System.Diagnostics.Stopwatch.StartNew();

        bool paused, disposed, scanDeleted;
        long saveAtMs;
        LinkStatus shownState;
        string shownReason, shownName;

        /// <param name="services">Holding the services this one builds on.</param>
        public LinkService(HudApp app, HudServices services, LinkParts parts)
        {
            this.app = app;
            files = parts.Files;
            catalog = services.Get<CatalogService>();
            content = new LinkContent(app, catalog, services.Get<WeatherService>());

            PairingRecord record = files.LoadPairing();
            SyncIndex index;
            StoredIndex stored = files.LoadIndex(out index);
            // A new index comes with a new device id, but the PC knows this headset by the old one.
            if (stored != StoredIndex.Read && record != null) index.DeviceId = record.DeviceId;
            ShippedProfiles shipped = HudStorage.LoadShippedProfiles();
            edits = new LinkEdits(index, stored, files.StateWasLost, shipped, () => content.Content);
            sync = new LinkSync(edits, content, shipped, text => Debug.Log("[HUD] Link: " + text));
            pictureQueue = new PictureQueue(files.LoadLacking());
            content.Lacking = pictureQueue.Lacking;
            pictures = new LinkPictures(catalog, pictureQueue, id => sync.PictureStored(id, HudTime.Now.UtcMs));
            connection = new LinkConnection(parts, record, index.DeviceId,
                new LinkScanServer(app, services.Get<DescriberService>()));

            sync.PicturesWanted += ids => pictureQueue.Upload(ids);
            sync.PictureMissing += (id, info) => pictureQueue.Download(id, info);
            connection.Up += LinkUp;
            connection.Down += LinkDown;
            connection.ClockMoved += () => sync.SetOffset(connection.OffsetMs);
            connection.Received += message => sync.Receive(message, HudTime.Now.UtcMs);
            connection.UnpairedByPc += name => app.Alerts.Notify("Unpaired by " + name);
            app.StateMarked += edits.MarkState;
            app.Profiles.Changed += edits.MarkProfiles;
            app.PauseChanged += PauseChanged;
            catalog.EntryChanged += EntryChanged;

            connection.Start();
            shownState = State;
            shownName = PcName;
        }

        // ---- For the settings page and pair mode

        /// <summary>
        /// <see cref="State"/>, <see cref="Reason"/> or <see cref="PcName"/> changed. Raised from
        /// <see cref="Tick"/>, and not for <see cref="LastSyncUtcMs"/>, which moves with every edit.
        /// </summary>
        public event Action Changed;

        public LinkStatus State { get { return connection.State; } }

        /// <summary>Why the PC is out of reach, as a sentence for the wearer; null when it is not.</summary>
        public string Reason { get { return connection.Reason; } }

        /// <summary>The paired PC's name, or null when not paired.</summary>
        public string PcName { get { return connection.PcName; } }

        /// <summary>When both sides last agreed, by the headset's clock; 0 if not since the app started.</summary>
        public long LastSyncUtcMs { get { return sync.LastSyncUtcMs; } }

        /// <summary>
        /// The link runs over the plain TCP socket because the platform's failed. Only telling while
        /// <see cref="LinkStatus.Connected"/>: until something answers, the two take turns.
        /// </summary>
        public bool UsesFallbackSocket { get { return connection.UsesFallbackSocket; } }

        /// <summary>
        /// How the newest pairing attempt stands, by either route. Failed without a message before the
        /// first one and after <see cref="Abort"/>.
        /// </summary>
        public PairStatus Status() { return connection.Attempt; }

        /// <summary>
        /// Pairs with the PC whose QR code holds this text. Success replaces the PC paired before, and the
        /// Scan server set before; failure goes back to it.
        /// </summary>
        public void Pair(string qrText)
        {
            PairingPayload payload;
            switch (PairingPayload.TryParseUri(qrText, out payload))
            {
                case PairingParse.Ok: Begin(payload); break;
                case PairingParse.VersionUnsupported: connection.Refuse("That code needs a newer HUD or PC app."); break;
                default: connection.Refuse("That is not a pairing code."); break;
            }
        }

        /// <summary>Pairs by the code shown on the PC. Otherwise like <see cref="Pair"/>.</summary>
        /// <param name="address">A local IP address; it may carry its own ":port".</param>
        /// <param name="port">0 for the usual one; ignored if the address carries one.</param>
        /// <param name="code">As typed.</param>
        public void PairWithCode(string address, int port, string code)
        {
            string typed = (address ?? "").Trim();
            if (port != 0 && typed.IndexOf(':') < 0) typed += ":" + port;
            PairingPayload payload;
            switch (PairingPayload.TryParseTyped(typed, code, out payload))
            {
                case PairingParse.Ok: Begin(payload); break;
                case PairingParse.BadCode: connection.Refuse("The code has 8 letters and digits."); break;
                default: connection.Refuse("Enter the PC's local IP address."); break;
            }
        }

        void Begin(PairingPayload payload)
        {
            if (!disposed) connection.Pair(payload);
        }

        /// <summary>
        /// Gives up a running pairing attempt and goes back to the PC paired before, if any. Does nothing
        /// when none is running.
        /// </summary>
        public void Abort()
        {
            if (!disposed) connection.Abort();
        }

        /// <summary>
        /// Unpairs; notes, profiles and scans stay on both sides. Without a link the PC is not told, and
        /// goes on listing this headset until it is removed there.
        /// </summary>
        public void Forget()
        {
            if (!disposed) connection.Forget();
        }

        /// <summary>Tries the PC now instead of waiting, for example after it refused.</summary>
        public void Reconnect()
        {
            if (!disposed) connection.Reconnect();
        }

        // ---- Wiring

        void LinkUp()
        {
            PairingRecord pc = connection.Record;
            byte[] secret;
            if (pc == null || !pc.TryGetSecret(out secret)) return;
            pictures.LinkUp(pc.Addresses[0], pc.Port, pc.DeviceId, secret);
            sync.Start(connection.Send, connection.OffsetMs, HudTime.Now.UtcMs);
        }

        void LinkDown()
        {
            sync.Stop();
            pictures.LinkDown();
        }

        /// <summary>
        /// A change from the PC is marked too: its revision is stored right after, so comparing finds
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
            connection.Tick(nowMs, now.UtcMs);
            if (!sync.Tick(nowMs, now.UtcMs)) connection.Fail(LinkErrors.Timeout);
            pictures.Tick(edits.LinkTime(now.UtcMs));
            if (scanDeleted)
            {
                scanDeleted = false;
                sync.TakeEdits(now.UtcMs);
            }
            // A kill before the index holds a delete would have the PC send the document back.
            if (edits.TombstoneUnsaved && !app.HasUnsavedChanges)
            {
                edits.TombstoneUnsaved = false;     // once: a failed save is retried like any other
                saveAtMs = nowMs;
            }
            if (nowMs >= saveAtMs) saveAtMs = nowMs + (Save() ? SaveIntervalMs : SaveRetryMs);
            ShowChanges();
        }

        /// <summary>
        /// Saves the revisions, but never ahead of the content: after a crash, new revisions beside old
        /// content would overwrite the PC's.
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
                connection.Start();
                return;
            }
            sync.TakeEdits(HudTime.Now.UtcMs);
            connection.Stop();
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
            sync.TakeEdits(HudTime.Now.UtcMs);
            connection.Drop();
            Save();
        }

        bool shownSynced;

        void ShowChanges()
        {
            bool synced = LastSyncUtcMs > 0;
            if (State == shownState && Reason == shownReason && PcName == shownName && synced == shownSynced) return;
            shownSynced = synced;
            shownState = State;
            shownReason = Reason;
            shownName = PcName;
            Changed?.Invoke();
        }
    }
}
