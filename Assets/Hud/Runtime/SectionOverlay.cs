using System;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// What edit mode draws over one section: corner brackets, the section's name and the controls for
    /// the current state. There is no plate, so the widgets underneath stay visible. It only shows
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

        // The drawing in progress.
        Ui ui;
        RectTransform column, row;
        float rowUsed;

        public RectTransform Canvas { get; private set; }

        public SectionOverlay(HudApp app, EditMode edit, SectionSpec spec)
        {
            this.app = app;
            this.edit = edit;
            this.spec = spec;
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

            float arm = ui.Theme.ControlHeight * BracketShare;
            foreach (Corner corner in Enum.GetValues(typeof(Corner))) ui.Bracket(Canvas, corner, arm);

            float gap = ui.Theme.Gap;
            var content = Ui.Stretch(Ui.Node(Canvas, "Content"), Ui.Padding, gap, Ui.Padding, gap);
            column = ui.Column(content, gap * RowGapShare, Ui.AnchorFor(spec.Id));
            NewRow();
            ui.Label(row, SectionName(spec.Id), TextStyle.Small);

            if (edit.IsMoving)
            {
                if (IsHere(edit.Selected)) DrawSource(); else DrawTarget();
            }
            else if (edit.AddingTo == spec.Id) DrawChoices();
            else DrawGroups(content);
        }

        // ---- States ----------------------------------------------------------------------

        void DrawGroups(RectTransform content)
        {
            var selected = edit.Selected;
            bool selectedHere = IsHere(selected);
            // Beside the name, to leave the height to the groups.
            if (!selectedHere && edit.Choices(spec.Id).Count > 0) ui.Button(row, "Add", () => edit.StartAdd(spec.Id));

            NewRow();
            Action hidePeers = null;
            int count = 0;
            foreach (var group in app.Active.GroupsIn(spec.Id))
            {
                string id = group.Id;
                bool isSelected = ReferenceEquals(group, selected);
                var button = Put(GroupName(group), () => edit.Select(id), isSelected, spec.Flow == FlowAxis.Vertical);
                if (!isSelected) hidePeers += () => button.gameObject.SetActive(false);
                count++;
            }
            if (!selectedHere) return;

            NewRow();
            Put("Move", edit.StartMove);
            if (count > 1)
            {
                Put("Earlier", () => edit.Shift(-1));
                Put("Later", () => edit.Shift(1));
            }
            if (selected.Widgets.Count > 1) Put("Split", () => edit.Split());
            Put("Remove", () => edit.Remove());

            // Corners cannot always hold every group as well as the actions.
            LayoutRebuilder.ForceRebuildLayoutImmediate(column);
            if (hidePeers != null && LayoutUtility.GetPreferredHeight(column) > content.rect.height) hidePeers();
        }

        void DrawSource()
        {
            NewRow();
            ui.Label(row, "Moving " + GroupName(edit.Selected), TextStyle.Small, color: ui.LiveColor);
            NewRow();
            Put("Cancel", edit.Cancel);
        }

        void DrawTarget()
        {
            NewRow();
            bool stacked = spec.Flow == FlowAxis.Vertical;
            var move = edit.CanPlace(spec.Id);
            bool any = move.Ok;
            if (move.Ok) Put("Place here", () => edit.Place(spec.Id), true);
            foreach (var group in app.Active.GroupsIn(spec.Id))
            {
                string id = group.Id;
                if (!edit.CanJoin(id).Ok) continue;
                Put("Join " + GroupName(group), () => edit.Join(id), false, stacked);
                any = true;
            }
            if (!any) ui.Label(row, ShortReason(move.Reason), TextStyle.Small);
        }

        /// <summary>One choice to a row where the section is tall enough, otherwise side by side.</summary>
        void DrawChoices()
        {
            var choices = edit.Choices(spec.Id);
            float rowHeight = ui.Theme.ControlHeight + ui.Theme.Gap * RowGapShare;
            // The name and Cancel take a row each.
            bool stacked = (choices.Count + 2) * rowHeight <= spec.Rect.Height - 2f * ui.Theme.Gap;

            NewRow();
            foreach (var choice in choices)
            {
                string id = choice.Id;
                Put(choice.Name, () => edit.Add(id), false, stacked);
            }
            Put("Cancel", edit.Cancel, false, stacked);
        }

        // ---- Laying out ------------------------------------------------------------------

        void NewRow()
        {
            row = ui.Row(column, ui.Theme.Gap, RowAnchor);
            rowUsed = 0f;
        }

        /// <summary>Adds a button to the current row, or to a new one if it is full.</summary>
        Button Put(string label, Action onClick, bool emphasised = false, bool ownRow = false)
        {
            if (ownRow && rowUsed > 0f) NewRow();
            var button = ui.Button(row, label, onClick, emphasised);
            float available = spec.Rect.Width - 2f * Ui.Padding;
            // A long list of names is cut short rather than pushed off the section.
            float width = Mathf.Min(button.GetComponent<LayoutElement>().preferredWidth, available);
            Ui.Layout(button, width: width);
            if (rowUsed > 0f && rowUsed + width > available)
            {
                NewRow();
                button.transform.SetParent(row, false);
            }
            rowUsed += width + ui.Theme.Gap;
            return button;
        }

        /// <summary>The section's own side, centred in the row.</summary>
        TextAnchor RowAnchor
        {
            get { return (TextAnchor)((int)TextAnchor.MiddleLeft + (int)Ui.AnchorFor(spec.Id) % 3); }
        }

        // ---- Wording ---------------------------------------------------------------------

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
