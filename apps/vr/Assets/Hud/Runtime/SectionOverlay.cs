using System;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// What edit mode draws over one section: corner brackets, the section's name and the controls for
    /// the current state. The brackets are live on the section being worked on, and a section that can
    /// take the moving group has a faint checker. There is no plate, so the widgets underneath stay visible. It only shows
    /// state and passes presses on; <see cref="EditMode"/> holds the state and makes the changes.
    /// </summary>
    public sealed class SectionOverlay
    {
        const float Depth = 0.9f;
        const int SortingOrder = 10;
        /// <summary>Length of a bracket's arms, as a share of a control's height.</summary>
        const float BracketShare = 0.5f;
        /// <summary>Space between rows, as a share of the theme's gap. Strips have no height to spare.</summary>
        const float RowGapShare = 0.5f;

        readonly HudApp app;
        readonly EditMode edit;
        readonly SectionSpec spec;
        readonly SectionOptions options;

        // The drawing in progress.
        Ui ui;
        RectTransform column;
        ButtonRows rows;

        public RectTransform Canvas { get; private set; }

        public SectionOverlay(HudApp app, EditMode edit, SectionSpec spec)
        {
            this.app = app;
            this.edit = edit;
            this.spec = spec;
            options = new SectionOptions(edit, Draw);
            Canvas = app.Rig.AddCanvas("Edit " + spec.Id, spec.Rect, Depth, SortingOrder);
        }

        public void Hide()
        {
            Ui.Clear(Canvas);
            Canvas.gameObject.SetActive(false);
        }

        /// <summary>Shows the overlay, redrawn from edit mode's current state.</summary>
        public void Draw()
        {
            Canvas.gameObject.SetActive(true);
            Ui.Clear(Canvas);
            ui = app.Ui;

            ui.Brackets(Canvas, ui.Theme.ControlHeight * BracketShare, IsWorkedOn);

            float gap = ui.Theme.Gap;
            var content = Ui.Stretch(Ui.Node(Canvas, "Content"), Ui.Padding, gap, Ui.Padding, gap);
            column = ui.Column(content, gap * RowGapShare, Ui.AnchorFor(spec.Id));
            rows = new ButtonRows(ui, column, spec.Rect.Width - 2f * Ui.Padding, RowAnchor);

            if (edit.IsChoosingOptions && IsHere(edit.Selected))
            {
                options.Draw(ui, content, rows, gap * RowGapShare);
                return;
            }
            options.Reset();

            DrawName();
            if (edit.IsMoving)
            {
                if (IsHere(edit.Selected)) DrawSource(); else DrawTarget();
            }
            else if (edit.AddingTo == spec.Id) DrawChoices();
            else DrawGroups(content, false);
        }

        // ---- States ----------------------------------------------------------------------

        void DrawName()
        {
            ui.Label(rows.NewRow(), SectionName(spec.Id), TextStyle.Title,
                color: IsWorkedOn ? ui.LiveColor : (Color?)null);
        }

        /// <summary>
        /// <paramref name="compact"/> leaves out the other groups and runs the actions on from the
        /// selected group's button, for when a row for each does not fit.
        /// </summary>
        void DrawGroups(RectTransform content, bool compact)
        {
            var selected = edit.Selected;
            bool selectedHere = IsHere(selected);
            // Beside the name, to leave the height to the groups.
            if (!selectedHere && edit.Choices(spec.Id).Count > 0) ui.Button(rows.Row, "Add", () => edit.StartAdd(spec.Id));

            rows.NewRow();
            Action hidePeers = null;
            int count = 0;
            foreach (var group in app.Active.GroupsIn(spec.Id))
            {
                string id = group.Id;
                bool isSelected = ReferenceEquals(group, selected);
                count++;
                if (compact && !isSelected) continue;
                var button = rows.Put(GroupName(group), () => edit.Select(id), isSelected, spec.Flow == FlowAxis.Vertical);
                if (!isSelected) hidePeers += () => button.gameObject.SetActive(false);
            }
            if (!selectedHere) return;

            if (!compact) rows.NewRow();
            rows.Put("Move", edit.StartMove);
            if (edit.CanChooseOptions) rows.Put("Options", edit.StartOptions);
            if (count > 1)
            {
                rows.Put("Earlier", () => edit.Shift(-1));
                rows.Put("Later", () => edit.Shift(1));
            }
            if (selected.Widgets.Count > 1) rows.Put("Split", () => edit.Split());
            rows.Put("Remove", () => edit.Remove());

            // Corners cannot always hold every group as well as the actions.
            if (compact || !Overflows(content)) return;
            if (hidePeers != null) hidePeers();
            if (!Overflows(content)) return;
            // Strips have no height for a second row of actions under the group.
            Ui.Clear(column);
            DrawName();
            DrawGroups(content, true);
        }

        bool Overflows(RectTransform content)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(column);
            return LayoutUtility.GetPreferredHeight(column) > content.rect.height;
        }

        void DrawSource()
        {
            ui.Label(rows.NewRow(), "Moving " + GroupName(edit.Selected), TextStyle.Small, color: ui.LiveColor);
            rows.NewRow();
            rows.Put("Cancel", edit.Cancel);
        }

        void DrawTarget()
        {
            rows.NewRow();
            bool stacked = spec.Flow == FlowAxis.Vertical;
            var move = edit.CanPlace(spec.Id);
            bool any = move.Ok;
            if (move.Ok) rows.Put("Place here", () => edit.Place(spec.Id), true);
            foreach (var group in app.Active.GroupsIn(spec.Id))
            {
                string id = group.Id;
                if (!edit.CanJoin(id).Ok) continue;
                rows.Put("Join " + GroupName(group), () => edit.Join(id), false, stacked);
                any = true;
            }
            if (any) MarkTarget(); else ui.Label(rows.Row, ShortReason(move.Reason), TextStyle.Small);
        }

        /// <summary>A faint fill behind everything, so that the places a group can go stand out.</summary>
        void MarkTarget()
        {
            var tint = ui.Primary;
            tint.a = ui.Theme.PatternOpacity;
            ui.Pattern(Canvas, PatternKind.Checker, tint);
        }

        /// <summary>One choice to a row where the section is tall enough, otherwise side by side.</summary>
        void DrawChoices()
        {
            var choices = edit.Choices(spec.Id);
            float rowHeight = ui.Theme.ControlHeight + ui.Theme.Gap * RowGapShare;
            // The name and Cancel take a row each.
            bool stacked = (choices.Count + 2) * rowHeight <= spec.Rect.Height - 2f * ui.Theme.Gap;

            rows.NewRow();
            foreach (var choice in choices)
            {
                string id = choice.Id;
                rows.Put(choice.Name, () => edit.Add(id), false, stacked);
            }
            rows.Put("Cancel", edit.Cancel, false, stacked);
        }

        // ---- Laying out ------------------------------------------------------------------

        /// <summary>The section's own side, centred in the row.</summary>
        TextAnchor RowAnchor
        {
            get { return (TextAnchor)((int)TextAnchor.MiddleLeft + (int)Ui.AnchorFor(spec.Id) % 3); }
        }

        // ---- Wording ---------------------------------------------------------------------

        /// <summary>Whether the selected group, or the widget being added, belongs to this section.</summary>
        bool IsWorkedOn { get { return IsHere(edit.Selected) || edit.AddingTo == spec.Id; } }

        bool IsHere(WidgetGroup group)
        {
            SectionId section;
            return group != null && SectionLayout.TryParse(group.Section, out section) && section == spec.Id;
        }

        static string GroupName(WidgetGroup group)
        {
            return string.Join(" + ", group.Widgets.ConvertAll(widget =>
            {
                var definition = WidgetRegistry.Find(widget.Widget);
                return definition != null ? definition.Name : widget.Widget;
            }));
        }

        /// <summary>The editor's reason, cut down to fit under a section's name.</summary>
        static string ShortReason(string reason)
        {
            switch (reason)
            {
                case ProfileEditor.NoRoom: return "No room";
                case ProfileEditor.CannotGoThere: return "Cannot go here";
                default: return reason;
            }
        }

        static string SectionName(SectionId id)
        {
            switch (id)
            {
                case SectionId.TopLeft: return "Top left";
                case SectionId.TopCenter: return "Top centre";
                case SectionId.TopRight: return "Top right";
                case SectionId.BottomLeft: return "Bottom left";
                case SectionId.BottomCenter: return "Bottom centre";
                case SectionId.BottomRight: return "Bottom right";
                default: return id.ToString();
            }
        }
    }
}
