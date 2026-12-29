using System;
using System.Collections;
using System.Collections.Generic;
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
        /// <summary>The UI kit for the current theme. Replaced on every rebuild.</summary>
        public Ui Ui { get; private set; }

        /// <summary>Raised after the widgets have been rebuilt.</summary>
        public event Action Rebuilt;

        /// <summary>How many widgets are currently on screen.</summary>
        public int WidgetCount { get { return widgets.Count; } }

        readonly List<WidgetBase> widgets = new List<WidgetBase>();
        const float DimmedAlpha = 0.1f;
        bool stateDirty, widgetsDimmed;
        float saveAt, nextTick;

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

            Alerts = new AlertOverlay(this);
            Services = HudServices.CreateAll(this);

            Input = new HudInput();
            Input.NextProfilePressed += NextProfile;
            Input.RecentrePressed += Rig.Recentre;
            Edit = new EditMode(this);
            Input.EditModePressed += Edit.Toggle;

            Rig.Apply(Active.Follow);
            Rebuild(true);
        }

        void OnDestroy()
        {
            Flush();
            DisposeWidgets();
            if (Input != null) Input.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var now = HudTime.Now;
            Services.Tick(now);
            Alerts.Tick();
            Edit.Tick();

            for (int i = 0; i < widgets.Count; i++) widgets[i].Frame(now);
            if (Time.unscaledTime >= nextTick)
            {
                nextTick = Time.unscaledTime + TickSeconds;
                for (int i = 0; i < widgets.Count; i++) widgets[i].Tick(now);
            }

            if (stateDirty && Time.unscaledTime >= saveAt) Flush();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Flush(); else nextTick = 0f;
        }

        void OnApplicationQuit() { Flush(); }

        // ---- Saving ----------------------------------------------------------------------

        /// <summary>Schedules a save of shared content. Saves are batched to once a second.</summary>
        public void MarkStateDirty()
        {
            if (!stateDirty) saveAt = Time.unscaledTime + SaveDelaySeconds;
            stateDirty = true;
        }

        public void SaveActiveProfile() { Profiles.Save(Active); }

        void Flush()
        {
            if (!stateDirty || State == null) return;
            stateDirty = false;
            if (!HudStorage.SaveState(State)) Debug.LogWarning("[HUD] Could not save state to " + HudStorage.StatePath);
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
            if (Edit == null || !Edit.IsActive) Alerts.Show("Profile", Active.Name);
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
            DisposeWidgets();
            var theme = Themes.Get(Active.ThemeId);
            Ui = new Ui(theme, State.Brightness);

            int index = 0;
            foreach (var spec in SlotLayout.All)
            {
                var slot = Rig.Slot(spec.Id);
                Ui.Clear(slot);
                var group = slot.GetComponent<CanvasGroup>();
                group.alpha = widgetsDimmed ? DimmedAlpha : 1f;

                var placement = Active.At(spec.Id);
                var definition = placement != null ? WidgetRegistry.Find(placement.Widget) : null;
                if (definition == null || !SlotLayout.Fits(definition.Sizes, spec.Id)) continue;

                var content = Ui.Panel(slot);
                var widget = definition.Create();
                var context = new WidgetContext
                {
                    App = this, Ui = Ui, Slot = spec.Id, Size = spec.Size, Placement = placement,
                    ContentSize = slot.sizeDelta - Vector2.one * (2f * Ui.Padding)
                };
                try
                {
                    widget.Attach(context, content);
                    widgets.Add(widget);
                }
                catch (Exception e)
                {
                    // One broken widget must not take the rest of the HUD down.
                    Debug.LogException(e);
                    Ui.Clear(slot);
                    continue;
                }

                if (animate && !widgetsDimmed && theme.EnterSeconds > 0f)
                    StartCoroutine(FadeIn(group, index * theme.EnterStaggerSeconds, theme.EnterSeconds));
                index++;
            }

            nextTick = 0f;
            var handler = Rebuilt;
            if (handler != null) handler();
        }

        /// <summary>Fades the widgets right back so edit-mode overlays are readable on top of them.</summary>
        public void SetWidgetsDimmed(bool dimmed)
        {
            widgetsDimmed = dimmed;
            StopAllCoroutines();
            foreach (var spec in SlotLayout.All)
                Rig.Slot(spec.Id).GetComponent<CanvasGroup>().alpha = dimmed ? DimmedAlpha : 1f;
        }

        void DisposeWidgets()
        {
            StopAllCoroutines();
            for (int i = 0; i < widgets.Count; i++)
            {
                try { widgets[i].Dispose(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            widgets.Clear();
        }

        static IEnumerator FadeIn(CanvasGroup group, float delay, float seconds)
        {
            group.alpha = 0f;
            float start = Time.unscaledTime + delay;
            while (Time.unscaledTime < start) yield return null;
            while (group != null)
            {
                float t = (Time.unscaledTime - start) / seconds;
                group.alpha = Mathf.Clamp01(t);
                if (t >= 1f) yield break;
                yield return null;
            }
        }
    }
}
