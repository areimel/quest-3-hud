using System;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>Headset battery level and charging state, with the time since the app started
    /// where a corner has room for it.</summary>
    public sealed class BatteryWidget : WidgetBase
    {
        const long PollMs = 5000;
        /// <summary>Line height as a share of font size, for the fonts the themes ship.</summary>
        const float LineRatio = 1.3f;
        /// <summary>Gauge length in list rows.</summary>
        const float CornerGaugeRows = 4f, StripGaugeRows = 3f;
        /// <summary>The gauge's scale: quarters, with a long tick at the half.</summary>
        const int ScaleSteps = 4, QuarterSteps = 2;
        /// <summary>Clear space between the gauge and its scale, and the scale's height, in gaps.</summary>
        const float ScaleClear = 0.35f, ScaleHeight = 0.5f;

        TMP_Text percent, status, session;
        HudBar bar;
        long polledAtMs;
        long shownMinutes;

        protected override void Build()
        {
            polledAtMs = 0;
            shownMinutes = -1;
            session = null;
            if (Ctx.Size == SlotSize.Strip) BuildStrip(); else BuildCorner();
        }

        void BuildCorner()
        {
            var anchor = global::Hud.Ui.AnchorFor(Ctx.Section);
            var align = global::Hud.Ui.AlignFor(Ctx.Section);
            var column = Ui.Column(Root, Ui.Theme.Gap, anchor);

            var readout = Ui.Readout(column, "", TextStyle.Value, align);
            percent = readout.Value;
            status = readout.Caption;

            // The gauge goes between the value and its caption, in a row so it keeps its own length.
            var gaugeRow = Ui.Row(readout.Root, 0f, anchor);
            gaugeRow.SetSiblingIndex(percent.transform.GetSiblingIndex() + 1);

            float withSession = (Ui.FontSize(TextStyle.Value) + 2f * Ui.FontSize(TextStyle.Small)) * LineRatio
                + 2f * Ui.Theme.Gap;
            bool timed = Ctx.ContentSize.y >= withSession;

            // The scale comes second to the session time: it goes only where both fit.
            float line = Ui.FontSize(TextStyle.Small) * LineRatio;
            float withScale = Ui.FontSize(TextStyle.Value) + 2f * Ui.Theme.Gap + line
                + (timed ? Ui.Theme.Gap + line : 0f);
            bool scaled = Ctx.ContentSize.y >= withScale;
            if (scaled)
            {
                // Figures have no descenders, so their line gives up the height the scale needs.
                percent.overflowMode = TextOverflowModes.Overflow;
                global::Hud.Ui.Layout(percent, height: Ui.FontSize(TextStyle.Value));
            }
            BuildGauge(gaugeRow, CornerGaugeRows, scaled);

            if (timed) session = Ui.Label(column, "", TextStyle.Small, align);
        }

        void BuildStrip()
        {
            var column = Ui.Column(Root, 0f, global::Hud.Ui.AnchorFor(Ctx.Section));
            var row = Ui.Row(column, Ui.Theme.Gap, TextAnchor.MiddleCenter);
            percent = Ui.Label(row, "", TextStyle.Value);
            BuildGauge(row, StripGaugeRows, true);
            status = Ui.Label(row, "", TextStyle.Small);
        }

        void BuildGauge(Transform row, float lengthInRows, bool scaled)
        {
            float length = Ui.Theme.RowHeight * lengthInRows;
            var stack = Ui.Column(row, scaled ? Ui.Theme.Gap * ScaleClear : 0f);
            global::Hud.Ui.Layout(stack, width: length, flexWidth: 0f, flexHeight: 0f);
            bar = Ui.Gauge(stack, false, Ui.Theme.Gap);
            global::Hud.Ui.Layout(bar.Root, width: length, flexWidth: 0f);
            if (scaled) Ui.Ruler(stack, false, length, Ui.Theme.Gap * ScaleHeight, ScaleSteps, QuarterSteps);
        }

        public override void Tick(HudTime now)
        {
            // The second test recovers if the device clock is set backwards.
            if (polledAtMs == 0 || now.UtcMs - polledAtMs >= PollMs || now.UtcMs < polledAtMs)
            {
                polledAtMs = now.UtcMs;
                PollBattery();
            }

            if (session == null) return;
            var elapsed = TimeSpan.FromSeconds(Time.realtimeSinceStartupAsDouble);
            long minutes = (long)elapsed.TotalMinutes;
            if (minutes == shownMinutes) return;
            shownMinutes = minutes;
            session.text = "Session " + ClockFormat.Duration(elapsed);
        }

        void PollBattery()
        {
            float level = SystemInfo.batteryLevel;
            var state = SystemInfo.batteryStatus;
            bool charging = state == BatteryStatus.Charging || state == BatteryStatus.Full;
            bool known = BatteryFormat.IsKnown(level);
            bool low = BatteryFormat.IsLow(level, charging);

            percent.text = BatteryFormat.Percent(level);
            // Literals, so assigning an unchanged one costs nothing.
            status.text = low ? "Low battery" : (charging ? "Charging" : (known ? "On battery" : "Level unknown"));

            Ui.SetAlert(percent, low);
            Ui.SetAlert(status, low, resting: Ui.Muted);
            bar.SetColor(low ? Ui.Alert : Ui.Primary);
            bar.Set(known ? level : 0f);
        }
    }
}
