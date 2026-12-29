using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The HUD's composition root: loads saved data, owns the rig and services, and (re)builds the
    /// widgets for the active profile. Everything is rebuilt from scratch on any theme, profile or
    /// layout change, which keeps widgets free of restyling code.
    /// </summary>
    public sealed class HudApp : MonoBehaviour
    {
        const float TickSeconds = 0.2f;
        const float SaveDelaySeconds = 1f;
        const float SaveRetrySeconds = 10f;

        public static HudApp Instance { get; private set; }

        public AppState State { get; private set; }
        public ProfileStore Profiles { get; private set; }
        public ThemeStore Themes { get; private set; }
        public Profile Active { get; private set; }
        public HudServices Services { get; private set; }
        public HudRig Rig { get; private set; }
        public HudInput Input { get; private set; }
        public AlertOverlay Alerts { get; private set; }
        public EditMode Edit { get; private set; }
        public VisorModeHost Modes { get; private set; }
        /// <summary>The UI kit for the current theme. Replaced on every rebuild.</summary>
        public Ui Ui { get; private set; }
        /// <summary>The same look drawn flat, for the head-locked centre. Also replaced on every rebuild.</summary>
        public Ui FlatUi { get; private set; }

        /// <summary>Raised after the widgets have been rebuilt.</summary>
        public event Action Rebuilt;

        /// <summary>How many widgets are currently on screen.</summary>
        public int WidgetCount { get { return widgets != null ? widgets.Count : 0; } }

        WidgetHost widgets;
        bool stateDirty;
        float saveAt, nextTick, profileSaveAt;
        Profile unsavedProfile;     // the last layout that could not be written

        void Awake()
        {
            Instance = this;
            State = HudStorage.LoadState();
            Themes = HudStorage.LoadThemes();
            Profiles = HudStorage.LoadProfiles();
            Active = Profiles.Get(State.ActiveProfileId);
            State.ActiveProfileId = Active.Id;

            Rig = new GameObject("HUD Rig").AddComponent<HudRig>();
            Rig.transform.SetParent(transform, false);
            Rig.Build();

            widgets = new WidgetHost(this);
            Alerts = new AlertOverlay(this);
            Services = HudServices.CreateAll(this);

            Input = new HudInput();
            Input.NextProfilePressed += NextProfile;
            Input.RecentrePressed += () => { Alerts.Acknowledge(); Rig.Recentre(); };
            Edit = new EditMode(this);
            Input.EditModePressed += () => { Alerts.Acknowledge(); Edit.Toggle(); };
            Modes = new VisorModeHost(this);
            Input.NextModePressed += Modes.Next;

            Rig.Apply(Active.Follow);
            Rebuild(true);
        }

        void OnDestroy()
        {
            Flush();
            if (Services != null) Services.Dispose();
            if (Modes != null) Modes.Dispose();
            if (widgets != null) widgets.Dispose();
            if (Input != null) Input.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var now = HudTime.Now;
            Services.Tick(now);
            Alerts.Tick();
            Edit.Tick();
            Modes.Tick(now);

            widgets.Frame(now);
            if (Time.unscaledTime >= nextTick)
            {
                nextTick = Time.unscaledTime + TickSeconds;
                widgets.Tick(now);
            }

            if (stateDirty && Time.unscaledTime >= saveAt) Flush();
            if (unsavedProfile != null && Time.unscaledTime >= profileSaveAt) SaveProfile(unsavedProfile);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Flush();
                if (unsavedProfile != null) SaveProfile(unsavedProfile);
            }
            else nextTick = 0f;
        }

        void OnApplicationQuit() { Flush(); }

        // ---- Saving ----------------------------------------------------------------------

        /// <summary>Schedules a save of shared content. Saves are batched to once a second.</summary>
        public void MarkStateDirty()
        {
            if (!stateDirty) saveAt = Time.unscaledTime + SaveDelaySeconds;
            stateDirty = true;
        }

        /// <summary>Saves the layout now. A failed save is reported once and retried, like shared content.</summary>
        public void SaveActiveProfile() { SaveProfile(Active); }

        void SaveProfile(Profile profile)
        {
            if (Profiles.Save(profile))
            {
                if (unsavedProfile == profile) unsavedProfile = null;
                return;
            }
            if (unsavedProfile != profile)
            {
                Debug.LogWarning("[HUD] Could not save profile " + profile.Id + " to " + HudStorage.ProfilesDir);
                if (Alerts != null) Alerts.Notify("Could not save this layout.");
            }
            unsavedProfile = profile;
            profileSaveAt = Time.unscaledTime + SaveRetrySeconds;
        }

        void Flush()
        {
            if (!stateDirty || State == null) return;
            stateDirty = !HudStorage.SaveState(State);
            if (!stateDirty) return;
            // Still dirty, so Update tries again.
            saveAt = Time.unscaledTime + SaveRetrySeconds;
            Debug.LogWarning("[HUD] Could not save state to " + HudStorage.StatePath);
        }

        // ---- Profiles and themes ---------------------------------------------------------

        public void NextProfile() { SwitchProfile(Profiles.Next(Active.Id)); }

        public void SwitchProfile(string id)
        {
            Active = Profiles.Get(id);
            State.ActiveProfileId = Active.Id;
            MarkStateDirty();
            Rig.Apply(Active.Follow);
            Rebuild(true);
            if (Edit == null || !Edit.IsActive) Alerts.Notify(Active.Name);
        }

        public void SetTheme(string themeId)
        {
            Active.ThemeId = Themes.Get(themeId).Id;
            SaveActiveProfile();
            Rebuild(true);
        }

        /// <summary>Re-applies distance, scale and follow mode after they were edited.</summary>
        public void ApplyFollow(bool save = true)
        {
            Active.Follow.Clamp();
            Rig.Apply(Active.Follow);
            if (save) SaveActiveProfile();
        }

        /// <summary>Restores the shipped arrangement of the active profile.</summary>
        public bool ResetActiveProfile()
        {
            if (!Profiles.Reset(Active.Id)) return false;
            SwitchProfile(Active.Id);
            return true;
        }

        // ---- Building --------------------------------------------------------------------

        /// <summary>Destroys and recreates every widget for the active profile and theme.</summary>
        public void Rebuild(bool animate = false)
        {
            widgets.Clear();
            // Shared preferences reach the rig here, because changing one always ends in a rebuild.
            Rig.CurveRadius = State.Visor.CurveRadius;
            Rig.SwayEnabled = State.EffectsEnabled;

            var theme = Themes.Get(Active.ThemeId);
            Ui = new Ui(theme, State.Brightness, State.BrightRoom);
            FlatUi = new Ui(theme, State.Brightness, State.BrightRoom, bent: false);

            widgets.Build(Ui);
            Ui.Clear(Rig.Frame);
            VisorFrame.Build(Ui, Rig.Frame, widgets.Occupied);
            widgets.Reveal(theme, animate);

            nextTick = 0f;
            var handler = Rebuilt;
            if (handler != null) handler();
        }

        /// <summary>Fades the widgets back and stops them taking the ray, for edit mode.</summary>
        public void SetWidgetsDimmed(bool dimmed) { widgets.SetDimmed(dimmed); }
    }
}
