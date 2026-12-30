using System;
using System.Collections.Generic;
using System.Globalization;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The settings panel's page for the profile and how the HUD sits and follows.</summary>
    public sealed class ProfileSettingsPage : ISettingsPage
    {
        const float DeadZoneStep = 2f, DeadZoneMin = 6f, DeadZoneMax = 40f;
        const float EaseMin = 0.1f, EaseMax = 2f;
        static readonly float[] SwayStrengths = { 0f, 0.5f, 1f, FollowSettings.MaxSwayStrength };
        static readonly string[] SwayNames = { "Off", "Low", "Medium", "High" };
        static readonly string[] RowLabels =
        {
            "Profile", "Theme", "Follow", "Sway", "Dead zone", "Ease", "Distance", "Size"
        };
        static readonly string[] ActionNames = { "Duplicate", "Rename", "Reset", "Delete", "Sure?" };
        static readonly string[] SteppedNames = { "100%", "0.0 m" };

        enum Confirm { None, Reset, Delete }

        readonly HudApp app;
        readonly Action refresh;
        Confirm confirm;         // reset and delete lose work, so they take two presses
        Profile shownProfile;

        public ProfileSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> StepperValues { get { return SteppedNames; } }
        public IEnumerable<string> ButtonNames { get { return ActionNames; } }

        public IEnumerable<string> CycleValues
        {
            get
            {
                var names = new List<string> { "Room-pinned", "Medium" };
                foreach (var id in app.Profiles.Ids) names.Add(app.Profiles.Get(id).Name);
                foreach (var id in app.Themes.Ids) names.Add(app.Themes.Get(id).Name);
                return names;
            }
        }

        public void Disarm() { confirm = Confirm.None; }

        public List<Action<SettingsRows>> Rows()
        {
            // A confirmation asked for one profile must not carry over to another.
            if (!ReferenceEquals(shownProfile, app.Active))
            {
                shownProfile = app.Active;
                Disarm();
            }

            var follow = app.Active.Follow;
            var list = new List<Action<SettingsRows>>
            {
                rows => rows.Cycle("Profile", app.Active.Name,
                    () => app.SwitchProfile(app.Profiles.Next(app.Active.Id))),
                ProfileActions,
                rows => rows.Cycle("Theme", app.Themes.Get(app.Active.ThemeId).Name,
                    () => app.SetTheme(app.Themes.Next(app.Active.ThemeId))),
                rows => rows.Cycle("Follow", FollowName(follow.Mode), NextFollowMode)
            };

            if (follow.Mode == FollowMode.Sway)
            {
                int level = SwayLevel(follow.SwayStrength);
                list.Add(rows => rows.Cycle("Sway", SwayNames[level], () =>
                {
                    follow.SwayStrength = SwayStrengths[(level + 1) % SwayStrengths.Length];
                    ApplyFollow();
                }));
            }
            else if (follow.Mode == FollowMode.Lazy)
            {
                string degrees = Mathf.RoundToInt(follow.DeadZoneDegrees).ToString(CultureInfo.InvariantCulture) + "\u00B0";
                list.Add(rows => rows.Stepper("Dead zone", degrees, step =>
                {
                    follow.DeadZoneDegrees = Mathf.Clamp(follow.DeadZoneDegrees + step * DeadZoneStep, DeadZoneMin, DeadZoneMax);
                    ApplyFollow();
                }));
                list.Add(rows => rows.Stepper("Ease", SettingsRows.Number(follow.EaseSeconds, "0.0") + " s", step =>
                {
                    follow.EaseSeconds = SettingsRows.Tenths(follow.EaseSeconds, step, EaseMin, EaseMax);
                    ApplyFollow();
                }));
            }

            list.Add(rows => rows.Stepper("Distance", SettingsRows.Number(follow.Distance, "0.0") + " m", step =>
            {
                follow.Distance = SettingsRows.Tenths(follow.Distance, step, FollowSettings.MinDistance, FollowSettings.MaxDistance);
                ApplyFollow();
            }));
            list.Add(rows =>
            {
                // A tighter curve lowers the cap, so show and step from the size actually drawn.
                float max = SectionLayout.MaxScale(app.State.Visor.CurveRadius);
                float size = Mathf.Min(follow.Scale, max);
                rows.Stepper("Size", SettingsRows.Percent(size), step =>
                {
                    follow.Scale = SettingsRows.Tenths(size, step, FollowSettings.MinScale, max);
                    ApplyFollow();
                });
            });
            return list;
        }

        void ProfileActions(SettingsRows rows)
        {
            var row = rows.Line();
            rows.Share(row, "Duplicate", Duplicate);
            rows.Share(row, "Rename", Rename);
            if (app.Profiles.IsShipped(app.Active.Id))
                Dangerous(row, Confirm.Reset, "Reset", () => app.ResetActiveProfile());
            else
                Dangerous(row, Confirm.Delete, "Delete", Delete);
        }

        // Not a SettingsRows button: that would cancel the confirmation it is asking for.
        void Dangerous(Transform row, Confirm kind, string label, Action action)
        {
            bool armed = confirm == kind;
            var button = app.Ui.Button(row, armed ? "Sure?" : label, () =>
            {
                if (armed)
                {
                    confirm = Confirm.None;
                    action();
                }
                else
                {
                    confirm = kind;
                    refresh();
                }
            }, armed);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
        }

        // ---- Actions ---------------------------------------------------------------------

        void ApplyFollow()
        {
            app.ApplyFollow();
            refresh();
        }

        void NextFollowMode()
        {
            var follow = app.Active.Follow;
            switch (follow.Mode)
            {
                case FollowMode.Lazy: follow.Mode = FollowMode.Locked; break;
                case FollowMode.Locked: follow.Mode = FollowMode.RoomPinned; break;
                case FollowMode.RoomPinned: follow.Mode = FollowMode.Sway; break;
                default: follow.Mode = FollowMode.Lazy; break;
            }
            ApplyFollow();
        }

        void Duplicate()
        {
            var copy = app.Profiles.Duplicate(app.Active.Id, null);
            if (copy != null) app.SwitchProfile(copy.Id);
        }

        void Rename()
        {
            var keyboard = app.Services.Get<TextEntryService>();
            if (keyboard == null) return;
            // Held now: the wearer can switch profile while the keyboard is open.
            string id = app.Active.Id;
            keyboard.Request(app.Active.Name, text =>
            {
                app.Profiles.Rename(id, text);
                refresh();
            }, 24);
        }

        void Delete()
        {
            if (app.Profiles.Delete(app.Active.Id)) app.SwitchProfile(app.Profiles.Ids[0]);
        }

        // ---- Formatting ------------------------------------------------------------------

        /// <summary>The named level nearest to a strength, which a profile file can set freely.</summary>
        static int SwayLevel(float strength)
        {
            int nearest = 0;
            for (int i = 1; i < SwayStrengths.Length; i++)
                if (Mathf.Abs(SwayStrengths[i] - strength) < Mathf.Abs(SwayStrengths[nearest] - strength)) nearest = i;
            return nearest;
        }

        static string FollowName(FollowMode mode)
        {
            switch (mode)
            {
                case FollowMode.Locked: return "Locked";
                case FollowMode.RoomPinned: return "Room-pinned";
                case FollowMode.Sway: return "Sway";
                default: return "Lazy";
            }
        }
    }
}
