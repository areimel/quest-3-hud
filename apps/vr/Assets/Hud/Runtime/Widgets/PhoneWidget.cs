using Hud.Core;
using TMPro;
using UnityEngine;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>
    /// What the widgets fed by the paired phone share: they show only "No phone" while there is none,
    /// and rewrite their text only when the readings change.
    /// </summary>
    public abstract class PhoneReadingsWidget : WidgetBase
    {
        /// <summary>Line height as a share of font size, for the fonts the themes ship.</summary>
        protected const float LineRatio = 1.3f;

        PhoneSensorService service;
        PhoneSnapshot shown;
        bool present;

        protected TextAlignmentOptions Align { get { return HudUi.AlignFor(Ctx.Section); } }
        protected TextAnchor Anchor { get { return HudUi.AnchorFor(Ctx.Section); } }

        protected sealed override void Build()
        {
            service = Ctx.Service<PhoneSensorService>();
            present = service.IsPresent;
            shown = null;
            if (!present)
            {
                Ui.Label(Ui.Column(Root, 0f, Anchor), "No phone", TextStyle.Small, Align);
                return;
            }
            BuildReadings();
            Refresh(HudTime.Now);
        }

        public override void Tick(HudTime now)
        {
            if (service.IsPresent != present) Rebuild();
            else if (present) Refresh(now);
        }

        void Refresh(HudTime now)
        {
            var latest = service.Latest;
            if (ReferenceEquals(latest, shown) && !IsOutdated(now)) return;
            shown = latest;
            Show(latest, now);
        }

        /// <summary>Creates the elements, for when there is a phone.</summary>
        protected abstract void BuildReadings();

        protected abstract void Show(PhoneSnapshot latest, HudTime now);

        /// <summary>True when the text must be rewritten although the readings are the same.</summary>
        protected virtual bool IsOutdated(HudTime now) { return false; }

        /// <summary>A value label, named so that scene tests can find it.</summary>
        protected TMP_Text ValueLabel(Transform parent, string what, TextStyle style)
        {
            var label = Ui.Label(parent, "", style, Align);
            label.name = "Value " + what;
            return label;
        }

        /// <summary>Figures have no descenders, so their line gives up height the rows below need.</summary>
        protected void Tighten(TMP_Text value)
        {
            value.overflowMode = TextOverflowModes.Overflow;
            HudUi.Layout(value, height: Ui.FontSize(TextStyle.Value));
        }

        /// <summary>The theme's gap, or what is left of it when the rows need <paramref name="rows"/>.</summary>
        protected float SpacingFor(float rows)
        {
            return Mathf.Clamp(Ctx.ContentSize.y - rows, 0f, Ui.Theme.Gap);
        }
    }

    /// <summary>The paired phone's battery and mobile or Wi-Fi signal.</summary>
    public sealed class PhoneWidget : PhoneReadingsWidget
    {
        /// <summary>Gauge length in list rows.</summary>
        const float CornerGaugeRows = 4f, StripGaugeRows = 3f;

        TMP_Text percent, caption, signal;
        HudBar bar;

        protected override void BuildReadings()
        {
            if (Ctx.Size == SlotSize.Strip) BuildStrip(); else BuildCorner();
            caption.name = "Caption battery";
        }

        void BuildCorner()
        {
            float line = Ui.FontSize(TextStyle.Small) * LineRatio;
            float rows = Ui.FontSize(TextStyle.Value) + Ui.Theme.Gap + 2f * line;
            var column = Ui.Column(Root, SpacingFor(rows), Anchor);

            var readout = Ui.Readout(column, "", TextStyle.Value, Align);
            percent = readout.Value;
            percent.name = "Value battery";
            caption = readout.Caption;
            Tighten(percent);

            // The gauge goes between the value and its caption, in a row so it keeps its own length.
            var gaugeRow = Ui.Row(readout.Root, 0f, Anchor);
            gaugeRow.SetSiblingIndex(percent.transform.GetSiblingIndex() + 1);
            BuildGauge(gaugeRow, CornerGaugeRows);

            signal = ValueLabel(column, "signal", TextStyle.Small);
        }

        void BuildStrip()
        {
            var column = Ui.Column(Root, Ui.Theme.Gap, Anchor);
            var row = Ui.Row(column, Ui.Theme.Gap, TextAnchor.MiddleCenter);
            percent = ValueLabel(row, "battery", TextStyle.Value);
            BuildGauge(row, StripGaugeRows);
            caption = Ui.Label(row, "", TextStyle.Small);
            signal = ValueLabel(column, "signal", TextStyle.Small);
        }

        void BuildGauge(Transform row, float lengthInRows)
        {
            float length = Ui.Theme.RowHeight * lengthInRows;
            var stack = Ui.Column(row, 0f);
            HudUi.Layout(stack, width: length, flexWidth: 0f, flexHeight: 0f);
            bar = Ui.Gauge(stack, false, Ui.Theme.Gap);
            HudUi.Layout(bar.Root, width: length, flexWidth: 0f);
        }

        protected override void Show(PhoneSnapshot latest, HudTime now)
        {
            var battery = latest.Battery;
            int? level = battery != null ? battery.Percent : null;
            bool charging = battery != null && battery.Charging == true;
            float level01 = level.HasValue ? level.Value / 100f : -1f;
            bool low = BatteryFormat.IsLow(level01, charging);

            percent.text = PhoneFormat.Percent(level);
            caption.text = low ? "Phone low" : (charging ? "Phone charging" : "Phone battery");
            signal.text = PhoneFormat.Signal(latest.Signal);

            Ui.SetAlert(percent, low);
            Ui.SetAlert(caption, low, resting: Ui.Muted);
            bar.SetColor(low ? Ui.Alert : Ui.Primary);
            bar.Set(level.HasValue ? level01 : 0f);
        }
    }
}
