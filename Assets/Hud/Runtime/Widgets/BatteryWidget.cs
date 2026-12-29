using System;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>Headset battery level, charging state and time since the app started.</summary>
    public sealed class BatteryWidget : WidgetBase
    {
        const long PollMs = 5000;

        TMP_Text percent, status, session;
        HudBar bar;
        long polledAtMs;
        long shownMinutes;
        float shownLevel;

        protected override void Build()
        {
            polledAtMs = 0;
            shownMinutes = -1;
            shownLevel = float.NaN;
            if (Ctx.Size == SlotSize.Strip) BuildStrip(); else BuildCorner();
        }

        void BuildCorner()
        {
            var column = Ui.Column(Root, 2f);
            Ui.Label(column, "POWER", TextStyle.Title);

            var row = Ui.Row(column, 14f);
            percent = Ui.Label(row, "", TextStyle.Hero);
            var details = Ui.Column(row, 1f, TextAnchor.MiddleLeft);
            status = Ui.Label(details, "", TextStyle.Small);
            Ui.Label(details, "SESSION", TextStyle.Small);
            session = Ui.Label(details, "", TextStyle.Body);

            global::Hud.Ui.Spacer(column);
            bar = Ui.Bar(column, 10f);
            // A segmented bar is itself a layout group, which would otherwise stretch vertically.
            global::Hud.Ui.Layout(bar.Root, flexHeight: 0f);
        }

        void BuildStrip()
        {
            var row = Ui.Row(Root, 8f, TextAnchor.MiddleCenter);
            Ui.Label(row, "POWER", TextStyle.Title);
            percent = Ui.Label(row, "", TextStyle.Value);
            bar = Ui.Bar(row, 10f);
            global::Hud.Ui.Layout(bar.Root, flexHeight: 0f);
            status = Ui.Label(row, "", TextStyle.Small);
            Ui.Label(row, "SESSION", TextStyle.Small);
            session = Ui.Label(row, "", TextStyle.Body);
        }

        public override void Tick(HudTime now)
        {
            // The second test recovers if the device clock is set backwards.
            if (polledAtMs == 0 || now.UtcMs - polledAtMs >= PollMs || now.UtcMs < polledAtMs)
            {
                polledAtMs = now.UtcMs;
                PollBattery();
            }

            var elapsed = TimeSpan.FromSeconds(Time.realtimeSinceStartupAsDouble);
            long minutes = (long)elapsed.TotalMinutes;
            if (minutes == shownMinutes) return;
            shownMinutes = minutes;
            session.text = ClockFormat.Duration(elapsed);
        }

        void PollBattery()
        {
            float level = SystemInfo.batteryLevel;
            var state = SystemInfo.batteryStatus;
            bool charging = state == BatteryStatus.Charging || state == BatteryStatus.Full;
            bool known = BatteryFormat.IsKnown(level);

            // Literals, so assigning an unchanged one costs nothing.
            status.text = charging ? "CHARGING" : (known ? "ON BATTERY" : "UNKNOWN");

            bool low = BatteryFormat.IsLow(level, charging);
            percent.color = low ? Ui.Alert : Ui.Text;
            bar.SetColor(low ? Ui.Alert : Ui.Primary);

            if (level == shownLevel) return;
            shownLevel = level;
            percent.text = BatteryFormat.Percent(level);
            bar.Set(known ? level : 0f);
        }
    }
}
