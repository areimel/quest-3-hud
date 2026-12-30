using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Puts documents from the PC into the running HUD. Redrawing waits for <see cref="EndMessage"/>, so
    /// a message with many documents rebuilds the HUD once.
    /// </summary>
    public sealed class LinkContent : ILinkContent
    {
        readonly HudApp app;
        readonly CatalogService catalog;
        readonly WeatherService weather;
        /// <summary>By scan id. A picture never changes, and hashing its file is slow.</summary>
        readonly Dictionary<string, ScanPictureInfo> pictures = new Dictionary<string, ScanPictureInfo>();
        bool switched, replaced, redraw;

        public LinkContent(HudApp app, CatalogService catalog, WeatherService weather)
        {
            this.app = app;
            this.catalog = catalog;
            this.weather = weather;
        }

        public HudContent Content
        {
            get
            {
                var profiles = new List<Profile>();
                foreach (string id in app.Profiles.Ids) profiles.Add(app.Profiles.Get(id));
                return new HudContent { State = app.State, Profiles = profiles, Scans = catalog.Entries };
            }
        }

        /// <summary>By scan id, the pictures still to be downloaded (<see cref="PictureQueue.Lacking"/>).</summary>
        public IReadOnlyDictionary<string, ScanPictureInfo> Lacking { get; set; }

        public ScanPictureInfo PictureOf(ScanEntry entry)
        {
            return HudDocuments.PictureToSend(entry, FromFile, Lacking);
        }

        ScanPictureInfo FromFile(ScanEntry entry)
        {
            ScanPictureInfo info;
            if (pictures.TryGetValue(entry.Id, out info)) return info;
            info = ScanPictureInfo.Of(catalog.ReadPicture(entry.Id));
            if (info != null) pictures[entry.Id] = info;
            return info;
        }

        /// <summary>The scan's picture may have been replaced or deleted.</summary>
        public void ForgetPicture(string scanId) { pictures.Remove(scanId); }

        // ---- Profiles

        Profile Held(string id)
        {
            foreach (string held in app.Profiles.Ids)
                if (SameId(held, id)) return app.Profiles.Get(held);
            return null;
        }

        static bool SameId(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        bool IsActive(string id) { return SameId(id, app.State.ActiveProfileId); }

        public bool SaveProfile(Profile profile)
        {
            Profile before = Held(profile.Id);
            if (app.Profiles.Save(profile))
            {
                replaced |= IsActive(profile.Id);
                return true;
            }
            // The store keeps what it could not write, so put back what was there.
            if (before != null) app.Profiles.Save(before);
            else app.Profiles.Delete(profile.Id);
            return false;
        }

        public bool ResetProfile(string id)
        {
            if (!app.Profiles.Reset(id)) return false;
            replaced |= IsActive(id);
            return true;
        }

        public bool DeleteProfile(string id)
        {
            bool active = IsActive(id);
            if (!app.Profiles.Delete(id)) return false;
            if (active) Activate(app.Profiles.Ids[0]);
            return true;
        }

        /// <summary>Only names it; <see cref="EndMessage"/> shows it.</summary>
        void Activate(string id)
        {
            app.State.ActiveProfileId = id;
            app.MarkStateDirty();
            switched = true;
        }

        // ---- Shared content

        public NoteList ApplyNotes(NoteList list)
        {
            NoteList applied = app.State.Notes.Put(list.Id, list.Name, list.Lines);
            app.MarkStateDirty();
            return applied;
        }

        public bool DeleteNotes(string id)
        {
            if (!app.State.Notes.RemoveById(id)) return false;
            app.MarkStateDirty();
            return true;
        }

        public void ApplyTimer(TimerState timer)
        {
            TimerEdits.KeepAlertDue(app.State.Timer, timer);
            app.State.Timer = timer;    // TimerService raises or withdraws the alert
            app.MarkStateDirty();
        }

        public void ApplyWeather(WeatherSettings settings) { weather.Apply(settings); }

        public bool ApplyPrefs(PrefsBody prefs)
        {
            string before = HudDocuments.Hash(HudDocuments.WritePrefs(app.State));
            prefs.ApplyTo(app.State);
            app.State.Normalise();
            app.MarkStateDirty();
            redraw |= HudDocuments.Hash(HudDocuments.WritePrefs(app.State)) != before;

            Profile wanted = Held(prefs.ActiveProfileId);
            if (wanted == null) return false;
            if (!IsActive(wanted.Id)) Activate(wanted.Id);
            return true;
        }

        // ---- Scans

        public bool ApplyScan(ScanEntry entry)
        {
            catalog.BeginBatch();
            return catalog.Apply(entry);
        }

        public bool DeleteScan(string id)
        {
            catalog.BeginBatch();
            return catalog.RemoveRemote(id);
        }

        public bool EndMessage()
        {
            bool saved = catalog.EndBatch();
            bool show = switched, reload = replaced, rebuild = redraw;
            switched = replaced = redraw = false;
            // Each of these rebuilds the HUD, with the new preferences, so one is enough.
            if (show) app.SwitchProfile(app.State.ActiveProfileId);
            else if (reload) app.ReloadActiveProfile();
            else if (rebuild) app.Rebuild();
            return saved;
        }
    }
}
