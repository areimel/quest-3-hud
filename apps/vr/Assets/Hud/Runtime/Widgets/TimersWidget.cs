using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>The shared countdown, stopwatch or Pomodoro. <see cref="TimerService"/> runs it.</summary>
    public sealed class TimersWidget : WidgetBase
    {
        const string ShortClock = "00:00";
        /// <summary>The edge gauge's scale: twelve steps, with a long tick each quarter.</summary>
        const int ScaleSteps = 12, QuarterSteps = 3;
        /// <summary>The fill behind a running time, as a multiple of the theme's pattern opacity.</summary>
        const float PlateStrength = 2.5f;

        TimerService timers;
        TMP_Text time, caption, detail;
        HudBar gauge;
        Image plate;
        Button start, pause, reset, length, mode;

        protected override void Build()
        {
            timers = Ctx.Service<TimerService>();
            detail = null;
            var column = Ui.Column(Root, Ui.Theme.Gap * 0.5f, HudUi.AnchorFor(Ctx.Section));

            if (Ctx.Size == SlotSize.Strip) BuildStrip(column);
            else if (Ctx.Size == SlotSize.Edge) BuildEdge(column);
            else BuildCorner(column);

            Tick(HudTime.Now);
        }

        /// <summary>A caption over one line: time, gauge and controls.</summary>
        void BuildStrip(RectTransform column)
        {
            caption = Text(column, TextStyle.Small);
            var row = Ui.Row(column, Ui.Theme.Gap, TextAnchor.MiddleCenter);
            time = Text(row, TextStyle.Value);
            AddPlate(row);
            AddGauge(row, false);
            AddControls(row, row, row);
        }

        void BuildCorner(RectTransform column)
        {
            var readout = Ui.Readout(column, "", TextStyle.Hero, HudUi.AlignFor(Ctx.Section));
            time = Trim(readout.Value, TextStyle.Hero);
            caption = readout.Caption;
            caption.overflowMode = TextOverflowModes.Overflow;
            AddPlate(Ui.Row(readout.Root, 0f, HudUi.AnchorFor(Ctx.Section)));
            AddGauge(column, false);
            var row = Ui.Row(column, Ui.Theme.Gap, HudUi.AnchorFor(Ctx.Section));
            AddControls(row, row, row);
        }

        /// <summary>A tall gauge at the outer edge, with the readout and stacked controls beside it.</summary>
        void BuildEdge(RectTransform column)
        {
            var align = HudUi.AnchorFor(Ctx.Section);
            var body = Ui.Row(column, Ui.Theme.Gap * 2f, align);
            // Only as tall as the readout, so the gauge matches it.
            HudUi.Layout(body, flexHeight: 0f);
            var scale = Ui.Row(body, Ui.Theme.Gap * 0.5f, align);
            AddGauge(scale, true);
            var ticks = Ui.Ruler(scale, true, 0f, Ui.Theme.Gap, ScaleSteps, QuarterSteps);
            var side = Ui.Column(body, Ui.Theme.Gap, align);
            if (Ctx.Anchor == SectionAnchor.Right)
            {
                // Mirrored: the gauge stays outermost.
                ticks.transform.SetAsFirstSibling();
                scale.SetAsLastSibling();
            }

            var readout = Ui.Readout(side, "", TextStyle.Hero, HudUi.AlignFor(Ctx.Section));
            time = Trim(readout.Value, TextStyle.Hero);
            caption = readout.Caption;
            caption.overflowMode = TextOverflowModes.Overflow;
            AddPlate(Ui.Row(readout.Root, 0f, HudUi.AnchorFor(Ctx.Section)));
            detail = Text(side, TextStyle.Small);
            AddControls(Ui.Row(side, 0f, align), Ui.Row(side, 0f, align), Ui.Row(side, 0f, align));
        }

        TMP_Text Text(Transform parent, TextStyle style)
        {
            var label = Ui.Label(parent, "", style, HudUi.AlignFor(Ctx.Section));
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        /// <summary>Figures have no descenders, so their line needs no more than the font size.</summary>
        TMP_Text Trim(TMP_Text figures, TextStyle style)
        {
            figures.overflowMode = TextOverflowModes.Overflow;
            HudUi.Layout(figures, height: Ui.FontSize(style));
            return figures;
        }

        /// <summary>
        /// Moves the time into a box of its own width at the same place in <paramref name="holder"/>'s
        /// parent, with a halftone fill behind it that shows while the timer runs.
        /// </summary>
        void AddPlate(RectTransform holder)
        {
            // A strip's holder is the line itself; elsewhere it is a new row that takes the time's place.
            if (time.transform.parent != holder) holder.SetSiblingIndex(time.transform.GetSiblingIndex());
            var box = Ui.Row(holder, 0f, HudUi.AnchorFor(Ctx.Section));
            if (time.transform.parent == holder) box.SetSiblingIndex(time.transform.GetSiblingIndex());
            time.transform.SetParent(box, false);
            plate = Ui.Pattern(box, PatternKind.Halftone, Ui.LiveColor);
        }

        void AddGauge(Transform parent, bool vertical)
        {
            gauge = Ui.Gauge(parent, vertical, Ui.Theme.Gap);
        }

        /// <summary>
        /// Three places that keep their size whatever they hold, so that no button moves under the ray:
        /// start or pause; reset or the countdown length; mode.
        /// </summary>
        void AddControls(Transform first, Transform second, Transform third)
        {
            // Each is made with its widest wording, which fixes its width.
            var primary = Slot(first);
            start = Button(primary, "Resume", timers.Toggle, true);
            pause = Button(primary, "Pause", timers.Toggle);
            float primaryWidth = Widest(start, pause);

            var middle = Slot(second);
            reset = Button(middle, "Reset", timers.Reset);
            length = Button(middle, TimerView.FormatLength(TimerEngine.PresetsMs[TimerEngine.PresetsMs.Length - 1]), timers.NextPreset);
            float middleWidth = Widest(reset, length);

            var last = Slot(third);
            mode = Button(last, "Mode", timers.NextMode);

            Fix(primary, primaryWidth);
            Fix(middle, middleWidth);
            Fix(last, Widest(mode, mode));
        }

        RectTransform Slot(Transform parent)
        {
            return Ui.Row(parent, 0f, HudUi.AnchorFor(Ctx.Section));
        }

        void Fix(RectTransform slot, float width)
        {
            HudUi.Layout(slot, width: width, height: Ui.Theme.ControlHeight, flexWidth: 0f);
        }

        static float Widest(Button a, Button b)
        {
            float width = Mathf.Max(a.GetComponent<LayoutElement>().minWidth, b.GetComponent<LayoutElement>().minWidth);
            HudUi.Layout(a, width: width);
            HudUi.Layout(b, width: width);
            return width;
        }

        Button Button(Transform parent, string label, Action onClick, bool emphasised = false)
        {
            return Ui.Button(parent, label, () => { onClick(); Tick(HudTime.Now); }, emphasised);
        }

        public override void Tick(HudTime now)
        {
            var view = TimerView.From(timers.State, now.UtcMs);
            bool strip = Ctx.Size == SlotSize.Strip;

            time.text = view.Time;
            // The strip's time keeps one width below an hour, so the controls beside it stay put.
            if (strip)
                HudUi.Layout(time, width: Mathf.Ceil(time.GetPreferredValues(
                    view.Time.Length > ShortClock.Length ? view.Time : ShortClock).x), flexWidth: 0f);

            // A corner has one line for both; an edge has a line each; a strip has no room for the count.
            caption.text = strip || detail != null || view.Detail.Length == 0
                ? view.Caption : view.Caption + ", " + view.Detail;
            if (detail != null) detail.text = view.Detail;

            if (view.Urgent) Ui.SetAlert(time, true);
            else Ui.SetLive(time, view.Running);
            var tint = view.Urgent ? Ui.Alert : Ui.LiveColor;
            tint.a = Ui.Theme.PatternOpacity * PlateStrength;
            plate.color = tint;
            plate.enabled = view.Running;
            gauge.SetColor(view.Urgent ? Ui.Alert : view.Running ? Ui.LiveColor : Ui.Primary);
            gauge.Set(view.Progress);

            var startText = start.GetComponentInChildren<TMP_Text>();
            if (!view.Running) startText.text = view.PrimaryLabel;
            Show(start, !view.Running);
            Show(pause, view.Running);

            // A strip is one line: while running, only Pause.
            bool secondary = !strip || !view.Running;
            length.GetComponentInChildren<TMP_Text>(true).text = view.Length;
            Show(reset, secondary && view.CanReset);
            Show(length, secondary && view.CanSetLength);
            Show(mode, secondary);
        }

        static void Show(Button button, bool on)
        {
            if (button.gameObject.activeSelf != on) button.gameObject.SetActive(on);
        }
    }
}
