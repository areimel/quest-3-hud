using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Rearranging the HUD with the controller ray (PRD sections 6.5 and 6.6): every slot gets an
    /// overlay with move, remove and add buttons, and the settings panel appears in the centre.
    /// Moving is click-to-move: pick a widget up, then press the slot it should go to. Every change
    /// is saved at once.
    /// </summary>
    public sealed class EditMode
    {
        const float OverlayDepth = 0.9f;
        const int OverlaySortingOrder = 10;
        const float OverlayAlpha = 0.7f;
        const float RowSpacing = 4f;

        readonly HudApp app;
        readonly SettingsPanel settings;
        readonly Dictionary<SlotId, RectTransform> overlays = new Dictionary<SlotId, RectTransform>();

        SlotId? moving;          // the slot whose widget is picked up
        SlotId? adding;          // the slot showing its list of widgets
        int addPage;
        Profile shownProfile;    // a different object means the profile was switched, reset or deleted

        public bool IsActive { get; private set; }

        public EditMode(HudApp app)
        {
            this.app = app;
            settings = new SettingsPanel(app, Exit);
            app.Rebuilt += OnRebuilt;
        }

        public void Toggle()
        {
            if (IsActive) Exit(); else Enter();
        }

        public void Enter()
        {
            if (IsActive) return;
            IsActive = true;
            ResetSelection();
            shownProfile = app.Active;
            app.SetWidgetsDimmed(true);
            app.Rig.Frozen = true;

            foreach (var spec in SlotLayout.All)
            {
                RectTransform overlay;
                if (!overlays.TryGetValue(spec.Id, out overlay))
                {
                    overlay = app.Rig.AddCanvas("Edit " + spec.Id, SectionRect(spec.Id), OverlayDepth, OverlaySortingOrder);
                    overlays[spec.Id] = overlay;
                }
                overlay.gameObject.SetActive(true);
            }

            RefreshOverlays();
            settings.Show();
        }

        public void Exit()
        {
            if (!IsActive) return;
            IsActive = false;
            ResetSelection();
            app.SetWidgetsDimmed(false);
            app.Rig.Frozen = false;
            foreach (var overlay in overlays.Values)
            {
                Ui.Clear(overlay);
                overlay.gameObject.SetActive(false);
            }
            settings.Hide();
        }

        /// <summary>Called every frame by the app. Edit mode is entirely event-driven.</summary>
        public void Tick() { }

        // Never call app.Rebuild() from here: this runs from inside it.
        void OnRebuilt()
        {
            if (!IsActive) return;
            if (!ReferenceEquals(shownProfile, app.Active))
            {
                shownProfile = app.Active;
                ResetSelection();
            }
            RefreshOverlays();
            settings.Refresh();
        }

        void ResetSelection()
        {
            moving = null;
            adding = null;
            addPage = 0;
        }

        // ---- Actions ---------------------------------------------------------------------

        void PickUp(SlotId slot)
        {
            ResetSelection();
            moving = slot;
            RefreshOverlays();
        }

        void OpenAddMenu(SlotId slot)
        {
            ResetSelection();
            adding = slot;
            RefreshOverlays();
        }

        void Cancel()
        {
            ResetSelection();
            RefreshOverlays();
        }

        void Remove(SlotId slot)
        {
            ResetSelection();
            if (app.Active.Clear(slot)) Commit(); else RefreshOverlays();
        }

        void Add(SlotId slot, string widgetId)
        {
            ResetSelection();
            if (app.Active.Place(slot, widgetId, WidgetRegistry.Fits)) Commit(); else RefreshOverlays();
        }

        void MoveTo(SlotId to)
        {
            if (!moving.HasValue) return;
            var from = moving.Value;
            ResetSelection();
            if (app.Active.Move(from, to, WidgetRegistry.Fits)) Commit(); else RefreshOverlays();
        }

        /// <summary>Autosaves and rebuilds; <see cref="OnRebuilt"/> then redraws the overlays.</summary>
        void Commit()
        {
            app.SaveActiveProfile();
            app.Rebuild();
        }

        // ---- Overlays --------------------------------------------------------------------

        void RefreshOverlays()
        {
            if (moving.HasValue && app.Active.At(moving.Value) == null) moving = null;

            var ui = app.Ui;
            foreach (var spec in SlotLayout.All)
            {
                RectTransform overlay;
                if (!overlays.TryGetValue(spec.Id, out overlay)) continue;
                Ui.Clear(overlay);

                // A themed panel made see-through: it outlines the slot and stops the ray reaching
                // the widget underneath.
                var content = ui.Dialog(overlay);
                Color tint = ui.Backplate;
                tint.a = OverlayAlpha;
                var plate = overlay.Find("Backplate");
                if (plate != null) plate.GetComponent<Image>().color = tint;

                var column = ui.Column(content, RowSpacing, TextAnchor.MiddleCenter);
                if (adding == spec.Id) BuildAddMenu(ui, column, spec);
                else if (moving == spec.Id) BuildPickedUp(ui, column, spec.Id);
                else if (moving.HasValue) BuildTarget(ui, column, spec.Id, moving.Value);
                else BuildIdle(ui, column, spec.Id);
            }
        }

        void BuildIdle(Ui ui, RectTransform column, SlotId slot)
        {
            Caption(ui, column, SlotName(slot), TextStyle.Small);
            var placement = app.Active.At(slot);
            if (placement == null)
            {
                var addRow = ui.Row(column, RowSpacing, TextAnchor.MiddleCenter);
                ui.Button(addRow, "ADD", () => OpenAddMenu(slot));
                return;
            }

            Caption(ui, column, WidgetName(placement), TextStyle.Title);
            var row = ui.Row(column, 8f, TextAnchor.MiddleCenter);
            ui.Button(row, "MOVE", () => PickUp(slot));
            ui.Button(row, "REMOVE", () => Remove(slot));
        }

        void BuildPickedUp(Ui ui, RectTransform column, SlotId slot)
        {
            Caption(ui, column, SlotName(slot), TextStyle.Small);
            Caption(ui, column, "MOVING: " + WidgetName(app.Active.At(slot)), TextStyle.Title);
            var row = ui.Row(column, RowSpacing, TextAnchor.MiddleCenter);
            ui.Button(row, "CANCEL", Cancel);
        }

        void BuildTarget(Ui ui, RectTransform column, SlotId to, SlotId from)
        {
            Caption(ui, column, SlotName(to), TextStyle.Small);
            var target = app.Active.At(to);
            if (target != null) Caption(ui, column, WidgetName(target), TextStyle.Title);

            // The same test Profile.Move makes, without changing anything.
            bool legal = WidgetRegistry.Fits(app.Active.At(from).Widget, to)
                && (target == null || WidgetRegistry.Fits(target.Widget, from));
            if (!legal)
            {
                Caption(ui, column, "DOES NOT FIT", TextStyle.Small);
                return;
            }
            var row = ui.Row(column, RowSpacing, TextAnchor.MiddleCenter);
            ui.Button(row, target == null ? "PLACE HERE" : "SWAP", () => MoveTo(to), true);
        }

        /// <summary>A header with CANCEL, then the widgets that fit this slot, paged if necessary.</summary>
        void BuildAddMenu(Ui ui, RectTransform column, SlotSpec spec)
        {
            var slot = spec.Id;
            var header = ui.Row(column, RowSpacing);
            global::Hud.Ui.Layout(header, flexHeight: 0f);
            ui.Label(header, SlotName(slot), TextStyle.Small);
            global::Hud.Ui.Spacer(header);
            ui.Button(header, "CANCEL", Cancel);

            var choices = new List<WidgetDefinition>();
            foreach (var def in WidgetRegistry.All)
                if (SlotLayout.Fits(def.Sizes, slot)) choices.Add(def);

            int perRow, maxRows;
            switch (spec.Size)
            {
                case SlotSize.Edge: perRow = 1; maxRows = 8; break;
                case SlotSize.Strip: perRow = 3; maxRows = 2; break;
                default: perRow = 2; maxRows = 4; break;
            }

            // When they do not all fit, the last button on each page is MORE.
            bool paged = choices.Count > perRow * maxRows;
            int pageSize = paged ? perRow * maxRows - 1 : choices.Count;
            int start = paged && addPage * pageSize < choices.Count ? addPage * pageSize : 0;
            int shown = Mathf.Min(pageSize, choices.Count - start);
            int buttons = paged ? shown + 1 : shown;

            RectTransform row = null;
            for (int i = 0; i < buttons; i++)
            {
                if (i % perRow == 0) row = ui.Row(column, RowSpacing, TextAnchor.MiddleCenter);
                Button button;
                if (i < shown)
                {
                    var def = choices[start + i];
                    button = ui.Button(row, def.Name, () => Add(slot, def.Id));
                }
                else
                {
                    int next = start + shown < choices.Count ? addPage + 1 : 0;
                    button = ui.Button(row, "MORE", () => { addPage = next; RefreshOverlays(); });
                }
                // Equal columns, so long names are cut short rather than pushed off the slot.
                global::Hud.Ui.Layout(button, width: 0f, flexWidth: 1f);
            }
        }

        static void Caption(Ui ui, Transform parent, string text, TextStyle style)
        {
            ui.Label(parent, text, style, TextAlignmentOptions.Center);
        }

        static string WidgetName(WidgetPlacement placement)
        {
            var def = WidgetRegistry.Find(placement.Widget);
            return def != null ? def.Name : placement.Widget;
        }

        /// <summary>Slots are named after the sections that replaced them.</summary>
        static FlatRect SectionRect(SlotId slot)
        {
            SectionId section;
            SectionLayout.TryParse(slot.ToString(), out section);
            return SectionLayout.Get(section).Rect;
        }

        static string SlotName(SlotId slot)
        {
            switch (slot)
            {
                case SlotId.TopLeft: return "TOP LEFT";
                case SlotId.TopCenter: return "TOP CENTRE";
                case SlotId.TopRight: return "TOP RIGHT";
                case SlotId.Left: return "LEFT";
                case SlotId.Right: return "RIGHT";
                case SlotId.BottomLeft: return "BOTTOM LEFT";
                case SlotId.BottomCenter: return "BOTTOM CENTRE";
                default: return "BOTTOM RIGHT";
            }
        }
    }
}
