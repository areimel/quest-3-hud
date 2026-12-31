using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Rearranging the HUD with the controller ray (PRD sections 6.5 and 6.6). Every section gets a
    /// light <see cref="SectionOverlay"/>, and the settings panel appears in the centre. The wearer
    /// selects a group, then moves, reorders, splits or removes it, or changes its widgets' options.
    /// <see cref="ProfileEditor"/> decides what is allowed; every change is saved at once. The overlays and the tests use the same actions.
    /// </summary>
    public sealed class EditMode
    {
        readonly HudApp app;
        readonly SettingsPanel settings;
        readonly Dictionary<SectionId, SectionOverlay> overlays = new Dictionary<SectionId, SectionOverlay>();

        string selectedId;
        Profile shownProfile;    // a different object means the profile was switched, reset or deleted

        public bool IsActive { get; private set; }

        /// <summary>The group whose actions are showing, or which is being moved. Null when there is none.</summary>
        public WidgetGroup Selected
        {
            get { return selectedId == null ? null : app.Active.Groups.Find(group => group.Id == selectedId); }
        }

        /// <summary>Whether the wearer is picking where the selected group should go.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>Whether the selected group's options are showing.</summary>
        public bool IsChoosingOptions { get; private set; }

        /// <summary>Whether the selected group has a widget with options.</summary>
        public bool CanChooseOptions { get { return HasOptions(Selected); } }

        /// <summary>The section showing its list of widgets to add.</summary>
        public SectionId? AddingTo { get; private set; }

        public EditMode(HudApp app)
        {
            this.app = app;
            settings = new SettingsPanel(app, Exit);
            app.Rebuilt += OnRebuilt;
        }

        // ---- Opening and closing ---------------------------------------------------------

        public void Toggle()
        {
            if (IsActive) Exit(); else Enter();
        }

        public void Enter()
        {
            if (IsActive) return;
            IsActive = true;
            app.Events.Publish(new EditModeChanged(true));
            ResetSelection();
            shownProfile = app.Active;
            // An empty notice clears a profile name still showing, which would sit over the overlays.
            app.Alerts.Notify(null);
            app.SetWidgetsDimmed(true);
            app.Rig.Frozen = true;

            foreach (var spec in SectionLayout.All)
                if (!spec.OverlayOnly && !overlays.ContainsKey(spec.Id))
                    overlays[spec.Id] = new SectionOverlay(app, this, spec);

            Refresh();
            settings.Show();
        }

        public void Exit()
        {
            if (!IsActive) return;
            IsActive = false;
            app.Events.Publish(new EditModeChanged(false));
            ResetSelection();
            app.SetWidgetsDimmed(false);
            app.Rig.Frozen = false;
            foreach (var overlay in overlays.Values) overlay.Hide();
            settings.Hide();
        }

        /// <summary>Called every frame by the app. Edit mode is entirely event-driven.</summary>
        public void Tick() { }

        /// <summary>The overlay canvas of a section, or null before edit mode has first been opened.</summary>
        public RectTransform Overlay(SectionId section)
        {
            SectionOverlay overlay;
            return overlays.TryGetValue(section, out overlay) ? overlay.Canvas : null;
        }

        // Never call app.Rebuild() from here: this runs from inside it.
        void OnRebuilt()
        {
            if (!IsActive) return;
            if (!ReferenceEquals(shownProfile, app.Active))
            {
                shownProfile = app.Active;
                ResetSelection();
            }
            Refresh();
            settings.Refresh();
        }

        void Refresh()
        {
            if (!IsActive) return;
            if (selectedId != null && Selected == null) ResetSelection();
            // The group may have changed under the options view.
            if (IsChoosingOptions && !CanChooseOptions) IsChoosingOptions = false;
            foreach (var overlay in overlays.Values) overlay.Draw();
        }

        void ResetSelection()
        {
            selectedId = null;
            IsMoving = false;
            IsChoosingOptions = false;
            AddingTo = null;
        }

        // ---- Choosing --------------------------------------------------------------------

        /// <summary>Shows a group's actions, or hides them if they are already showing.</summary>
        public void Select(string groupId)
        {
            bool showing = selectedId == groupId && !IsMoving;
            ResetSelection();
            if (!showing) selectedId = groupId;
            Refresh();
        }

        /// <summary>Starts picking a new section for the selected group.</summary>
        public void StartMove()
        {
            if (Selected == null) return;
            IsMoving = true;
            IsChoosingOptions = false;
            Refresh();
        }

        /// <summary>Shows the options of the selected group's widgets.</summary>
        public void StartOptions()
        {
            if (!CanChooseOptions) return;
            IsMoving = false;
            IsChoosingOptions = true;
            Refresh();
        }

        /// <summary>Goes back from the options to the selected group's actions.</summary>
        public void CloseOptions()
        {
            IsChoosingOptions = false;
            Refresh();
        }

        /// <summary>Lists the widgets that can be added to a section.</summary>
        public void StartAdd(SectionId section)
        {
            ResetSelection();
            AddingTo = section;
            Refresh();
        }

        public void Cancel()
        {
            ResetSelection();
            Refresh();
        }

        // ---- Changing the profile --------------------------------------------------------

        /// <summary>Moves the selected group to another section.</summary>
        public EditResult Place(SectionId target)
        {
            return Commit(profile => ProfileEditor.MoveGroup(profile, selectedId, target, WidgetRegistry.Fit));
        }

        /// <summary>Puts the selected group's widgets into another group.</summary>
        public EditResult Join(string targetGroupId)
        {
            return Commit(profile => ProfileEditor.MergeGroups(profile, selectedId, targetGroupId, WidgetRegistry.Fit));
        }

        /// <summary>Moves the selected group earlier (negative) or later in its section. It stays selected.</summary>
        public EditResult Shift(int delta)
        {
            return Commit(profile => ProfileEditor.Reorder(profile, selectedId, delta), true);
        }

        /// <summary>Moves the last widget of the selected group into its own group in the same section.</summary>
        public EditResult Split()
        {
            return Commit(profile => SplitLast(profile, Selected), true);
        }

        /// <summary>Removes the selected group and its widgets.</summary>
        public EditResult Remove()
        {
            return Commit(profile => ProfileEditor.RemoveGroup(profile, selectedId));
        }

        /// <summary>Adds a widget as a new group in the section chosen with <see cref="StartAdd"/>.</summary>
        public EditResult Add(string widgetId)
        {
            if (!AddingTo.HasValue) return EditResult.Refused(ProfileEditor.CannotGoThere);
            var section = AddingTo.Value;
            return Commit(profile => AddGroup(profile, section, widgetId));
        }

        /// <summary>
        /// Chooses a value of an option of a widget in the selected group, given by its place there.
        /// A multiple option switches that value on or off. The options stay showing.
        /// </summary>
        public EditResult SetOption(int index, string key, string value)
        {
            return Commit(profile => ChangeOption(Selected, index, key, value), true);
        }

        /// <summary>
        /// Makes a change, saves and rebuilds; <see cref="OnRebuilt"/> then redraws the overlays. A
        /// refused change says why and leaves everything as it was, so another choice can be made.
        /// </summary>
        EditResult Commit(Func<Profile, EditResult> change, bool keepSelection = false)
        {
            var result = change(app.Active);
            if (!result.Ok)
            {
                app.Alerts.Notify(result.Reason);
                return result;
            }
            if (!keepSelection) ResetSelection();
            app.SaveActiveProfile();
            app.Rebuild();
            return result;
        }

        // ---- What is allowed -------------------------------------------------------------

        /// <summary>Whether <see cref="Place"/> would be allowed, without doing it.</summary>
        public EditResult CanPlace(SectionId target)
        {
            return ProfileEditor.MoveGroup(app.Active.CopyForTrial(), selectedId, target, WidgetRegistry.Fit);
        }

        /// <summary>Whether <see cref="Join"/> would be allowed, without doing it.</summary>
        public EditResult CanJoin(string targetGroupId)
        {
            return ProfileEditor.MergeGroups(app.Active.CopyForTrial(), selectedId, targetGroupId, WidgetRegistry.Fit);
        }

        /// <summary>The widgets there is room for in a section.</summary>
        public List<WidgetDefinition> Choices(SectionId section)
        {
            var choices = new List<WidgetDefinition>();
            foreach (var widget in WidgetRegistry.All)
                if (AddGroup(app.Active.CopyForTrial(), section, widget.Id).Ok) choices.Add(widget);
            return choices;
        }

        // ---- Options ---------------------------------------------------------------------

        static bool HasOptions(WidgetGroup group)
        {
            return group != null && group.Widgets.Exists(widget =>
            {
                var definition = WidgetRegistry.Find(widget.Widget);
                return definition != null && definition.Options.Count > 0;
            });
        }

        static EditResult ChangeOption(WidgetGroup group, int index, string key, string value)
        {
            if (group == null) return EditResult.Refused(ProfileEditor.NoSuchGroup);
            if (index < 0 || index >= group.Widgets.Count) return EditResult.Refused(ProfileEditor.NoSuchWidget);
            var placement = group.Widgets[index];
            var definition = WidgetRegistry.Find(placement.Widget);
            if (definition != null)
                foreach (var option in definition.Options)
                    if (option.Key == key && option.Choose(placement, value)) return EditResult.Success();
            return EditResult.Refused(ProfileEditor.NoSuchWidget);
        }

        // ---- Edits made of editor operations ---------------------------------------------

        /// <summary>The editor adds to the section's last group, so a widget that joined one is split off.</summary>
        static EditResult AddGroup(Profile profile, SectionId section, string widgetId)
        {
            var added = ProfileEditor.AddWidget(profile, section, widgetId, WidgetRegistry.Fit);
            if (!added.Ok) return added;
            WidgetGroup last = null;
            foreach (var group in profile.GroupsIn(section)) last = group;
            return last.Widgets.Count > 1 ? SplitLast(profile, last) : added;
        }

        static EditResult SplitLast(Profile profile, WidgetGroup group)
        {
            SectionId section;
            if (group == null || !SectionLayout.TryParse(group.Section, out section))
                return EditResult.Refused(ProfileEditor.NoSuchGroup);
            return ProfileEditor.MoveWidgetToSection(profile, group.Id, group.Widgets.Count - 1, section, WidgetRegistry.Fit);
        }
    }
}
