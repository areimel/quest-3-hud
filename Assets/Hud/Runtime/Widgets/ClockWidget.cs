using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>Time, weekday and date from the device clock.</summary>
    public sealed class ClockWidget : WidgetBase
    {
        TMP_Text time, suffix, weekday, date;
        int shownMinute = -1;
        bool shown24;

        protected override void Build()
        {
            shownMinute = -1;
            if (Ctx.Size == SlotSize.Strip)
            {
                var row = Ui.Row(Root, 10f, TextAnchor.MiddleCenter);
                weekday = Ui.Label(row, "", TextStyle.Title);
                time = Ui.Label(row, "", TextStyle.Value, TextAlignmentOptions.Center);
                suffix = Ui.Label(row, "", TextStyle.Small);
                date = Ui.Label(row, "", TextStyle.Title);
                return;
            }

            var column = Ui.Column(Root, 2f, TextAnchor.MiddleLeft);
            var top = Ui.Row(column, 6f, TextAnchor.LowerLeft);
            time = Ui.Label(top, "", TextStyle.Hero);
            suffix = Ui.Label(top, "", TextStyle.Body, TextAlignmentOptions.BottomLeft, Ui.Muted);
            Ui.Divider(column);
            var bottom = Ui.Row(column, 8f);
            weekday = Ui.Label(bottom, "", TextStyle.Title);
            date = Ui.Label(bottom, "", TextStyle.Body);
        }

        public override void Tick(HudTime now)
        {
            int minute = now.Local.Hour * 60 + now.Local.Minute;
            if (minute == shownMinute && shown24 == State.Use24Hour) return;
            shownMinute = minute;
            shown24 = State.Use24Hour;

            time.text = ClockFormat.Time(now.Local, State.Use24Hour);
            suffix.text = State.Use24Hour ? "" : ClockFormat.AmPm(now.Local);
            weekday.text = ClockFormat.Weekday(now.Local);
            date.text = ClockFormat.Date(now.Local);
        }
    }
}
