using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The settings panel's page for the profile and its theme.</summary>
    public sealed class ProfileSettingsPage : ISettingsPage
    {
        static readonly string[] RowLabels = { "Profile", "Theme" };
        static readonly string[] ActionNames = { "Duplicate", "Rename", "Reset", "Delete", "Sure?" };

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

        public string Title { get { return "Profile"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return ActionNames; } }

        public IEnumerable<string> CycleValues
        {
            get
            {
                var names = new List<string>();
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

            return new List<Action<SettingsRows>>
            {
                rows => rows.Cycle("Profile", app.Active.Name,
                    () => app.SwitchProfile(app.Profiles.Next(app.Active.Id))),
                ProfileActions,
                rows => rows.Cycle("Theme", app.Themes.Get(app.Active.ThemeId).Name,
                    () => app.SetTheme(app.Themes.Next(app.Active.ThemeId)))
            };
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
    }
}
