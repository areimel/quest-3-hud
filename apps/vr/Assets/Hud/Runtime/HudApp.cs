using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        /// <summary>The app-wide event bus.</summary>
        public HudEvents Events { get; private set; }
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
        /// <summary>The thumbstick menus, one a controller.</summary>
        public RadialMenus Menus { get; private set; }
        /// <summary>The rays and landing dots of both controllers and hands.</summary>
        public HudPointers Pointers { get; private set; }
        public HudHands Hands { get; private set; }
        public ControllerModels Controllers { get; private set; }
        /// <summary>The UI kit for the current theme. Replaced on every rebuild.</summary>
        public Ui Ui { get; private set; }
        /// <summary>The same look drawn flat, for the head-locked centre. Also replaced on every rebuild.</summary>
        public Ui FlatUi { get; private set; }

        /// <summary>Raised after the widgets have been rebuilt.</summary>
        public event Action Rebuilt;

        /// <summary>Raised when shared content was changed and will be saved.</summary>
        public event Action StateMarked;

        /// <summary>Raised after saving when the app is paused (true), and when it resumes (false).</summary>
        public event Action<bool> PauseChanged;

        /// <summary>The link to the PC.</summary>
        public LinkService Link { get { return Services != null ? Services.Get<LinkService>() : null; } }

        /// <summary>Shared content or a layout is newer in memory than on disk.</summary>
        public bool HasUnsavedChanges { get { return stateDirty || unsavedProfile != null; } }

        /// <summary>How many widgets are currently on screen.</summary>
        public int WidgetCount { get { return widgets != null ? widgets.Count : 0; } }

        /// <summary>Adds the id of each widget on screen; a placement without room has none.</summary>
        public void AddShownWidgetIds(List<string> into) { widgets?.AddShownIds(into); }

        WidgetHost widgets;
        HudReactions reactions;
        bool stateDirty;
        float saveAt, nextTick, profileSaveAt;
        Profile unsavedProfile;     // the last layout that could not be written

        void Awake()
        {
            Instance = this;
            HudLogService.Prepare();
            Events = new HudEvents();
            State = HudStorage.LoadState();
            Themes = HudStorage.LoadThemes();
            Profiles = HudStorage.LoadProfiles();
            Active = Profiles.Get(State.ActiveProfileId);
            State.ActiveProfileId = Active.Id;

            Rig = new GameObject("HUD Rig").AddComponent<HudRig>();
            Rig.transform.SetParent(transform, false);
            Rig.Build();

            Pointers = new HudPointers(this);
            Hands = new HudHands(this);
            Controllers = new ControllerModels(this);
            SceneManager.sceneLoaded += OnSceneLoaded;

            widgets = new WidgetHost(this);
            Alerts = new AlertOverlay(this);
            reactions = new HudReactions(this);
            Services = HudServices.CreateAll(this);

            Input = new HudInput(Events);
            Input.NextProfilePressed += NextProfile;
            Input.RecentrePressed += () => { Alerts.Acknowledge(); Rig.Recentre(); };
            Edit = new EditMode(this);
            Input.EditModePressed += () => { Alerts.Acknowledge(); Edit.Toggle(); };
            Modes = new VisorModeHost(this);
            Input.NextModePressed += Modes.Next;
            Menus = new RadialMenus(this);

            Rig.Apply(Active.Follow);
            Rebuild(true);
        }

        void OnDestroy()
        {
            Flush();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Pointers != null) Pointers.Dispose();
            if (Hands != null) Hands.Dispose();
            if (Controllers != null) Controllers.Dispose();
            if (Services != null) Services.Dispose();
            if (Menus != null) Menus.Dispose();
            if (Modes != null) Modes.Dispose();
            if (widgets != null) widgets.Dispose();
            if (Input != null) Input.Dispose();
            if (reactions != null) reactions.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var now = HudTime.Now;
            // Seconds since launch: epoch seconds are too large for a float to step smoothly.
            VisorEffects.Tick((now.UtcMs - startedMs) / 1000f);
            Services.Tick(now);
            Alerts.Tick();
            Edit.Tick();
            Pointers.Tick();
            Controllers.Tick();
            Modes.Tick(now);
            Menus.Tick();

            widgets.Frame(now);
            if (Time.unscaledTime >= nextTick)
            {
                nextTick = Time.unscaledTime + TickSeconds;
                widgets.Tick(now);
            }

            if (stateDirty && Time.unscaledTime >= saveAt) Flush();
            if (unsavedProfile != null && Time.unscaledTime >= profileSaveAt) RetryProfile();
        }

        void OnApplicationPause(bool paused)
        {
            // First, so that it is in the file before the log's flush on PauseChanged.
            Events.Publish(new AppPaused(paused));
            if (paused)
            {
                Flush();
                if (unsavedProfile != null) RetryProfile();
            }
            else nextTick = 0f;
            PauseChanged?.Invoke(paused);
        }

        void OnApplicationQuit() { Flush(); }

        // ---- Saving ----------------------------------------------------------------------

        /// <summary>Schedules a save of shared content. Saves are batched to once a second.</summary>
        public void MarkStateDirty()
        {
            if (!stateDirty) saveAt = Time.unscaledTime + SaveDelaySeconds;
            stateDirty = true;
            StateMarked?.Invoke();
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
                HudLog.Warn("app", "Could not save profile " + profile.Id + " to " + HudStorage.ProfilesDir);
                Events.Publish(new SaveFailed("profile"));
                if (Alerts != null) Alerts.Notify("Could not save this layout.");
            }
            unsavedProfile = profile;
            profileSaveAt = Time.unscaledTime + SaveRetrySeconds;
        }

        void RetryProfile()
        {
            // Reset, deleted or replaced from the PC since: writing the old layout would undo that.
            if (!ReferenceEquals(Profiles.Get(unsavedProfile.Id), unsavedProfile)) unsavedProfile = null;
            else SaveProfile(unsavedProfile);
        }

        void Flush()
        {
            if (!stateDirty || State == null) return;
            stateDirty = !HudStorage.SaveState(State);
            if (!stateDirty) return;
            // Still dirty, so Update tries again.
            saveAt = Time.unscaledTime + SaveRetrySeconds;
            HudLog.Warn("app", "Could not save state to " + HudStorage.StatePath);
            Events.Publish(new SaveFailed("state"));
        }

        // ---- Profiles and themes ---------------------------------------------------------

        public void NextProfile() { SwitchProfile(Profiles.Next(Active.Id)); }

        public void SwitchProfile(string id)
        {
            Active = Profiles.Get(id);
            State.ActiveProfileId = Active.Id;
            MarkStateDirty();
            Events.Publish(new ProfileChanged(Active.Id));
            Rig.Apply(Active.Follow);
            Rebuild(true);
            if (Edit == null || !Edit.IsActive) Alerts.Notify(Active.Name);
        }

        /// <summary>Shows the active profile again after the store was given another version of it.</summary>
        public void ReloadActiveProfile()
        {
            Active = Profiles.Get(State.ActiveProfileId);
            State.ActiveProfileId = Active.Id;
            Rig.Apply(Active.Follow);
            Rebuild();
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

        readonly long startedMs = HudTime.Now.UtcMs;
        string shownThemeId;

        /// <summary>Destroys and recreates every widget for the active profile and theme.</summary>
        public void Rebuild(bool animate = false)
        {
            widgets.Clear();
            // Shared preferences reach the rig here, because changing one always ends in a rebuild.
            Rig.CurveRadius = State.Visor.CurveRadius;
            Rig.SwayEnabled = State.EffectsEnabled;

            var theme = Themes.Get(Active.ThemeId);
            // Materials and sprites read the dials as they are made, so the dials come first.
            var dials = EffectDials.Resolve(theme, State);
            VisorEffects.Apply(dials);
            Rig.Glass.Apply(theme, dials, State.Brightness);
            bool themeChanged = shownThemeId != null && shownThemeId != theme.Id;
            shownThemeId = theme.Id;
            Ui = new Ui(theme, State.Brightness, State.BrightRoom);
            FlatUi = new Ui(theme, State.Brightness, State.BrightRoom, bent: false);
            ApplyToRig();

            widgets.Build(Ui);
            Ui.Clear(Rig.Frame);
            VisorFrame.Build(Ui, Rig.Frame, widgets.Occupied);
            // Before the reveal: a theme change's pulse must win over the one an entrance starts.
            Events.Publish(new AppRebuilt(Active.Id, theme.Id, animate, themeChanged));
            widgets.Reveal(theme, animate);

            nextTick = 0f;
            var handler = Rebuilt;
            if (handler != null) handler();
        }

        /// <summary>Gives the scene's XR rig the theme's pointers, hands and controllers.</summary>
        void ApplyToRig()
        {
            Pointers.Apply(Ui.Accent);
            Hands.Apply(Ui.Accent);
            Controllers.Apply(Ui.Accent);
        }

        /// <summary>The app outlives a scene, so a rig that arrives with a new one is taken up here.</summary>
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Ui != null) ApplyToRig();
        }

        /// <summary>Fades the widgets back and stops them taking the ray, for edit mode.</summary>
        public void SetWidgetsDimmed(bool dimmed) { widgets.SetDimmed(dimmed); }
    }
}
