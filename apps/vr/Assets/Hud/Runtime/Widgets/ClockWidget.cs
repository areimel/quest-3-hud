using System.Globalization;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>Time, weekday and date from the device clock.</summary>
    public sealed class ClockWidget : WidgetBase
    {
        HudReadout clock;
        int shownMinute;
        bool shown24;

        protected override void Build()
        {
            shownMinute = -1;
            var column = Ui.Column(Root, Ui.Theme.Gap, global::Hud.Ui.AnchorFor(Ctx.Section));
            bool strip = Ctx.Size == SlotSize.Strip;
            clock = Ui.Readout(column, "", strip ? TextStyle.Value : TextStyle.Hero,
                global::Hud.Ui.AlignFor(Ctx.Section), strip);
        }

        public override void Tick(HudTime now)
        {
            int minute = now.Local.Hour * 60 + now.Local.Minute;
            if (minute == shownMinute && shown24 == State.Use24Hour) return;
            shownMinute = minute;
            shown24 = State.Use24Hour;

            clock.Value.text = ClockFormat.Time(now.Local, State.Use24Hour);
            string date = now.Local.ToString("ddd d MMM", CultureInfo.InvariantCulture);
            clock.Caption.text = State.Use24Hour ? date : date + ", " + ClockFormat.AmPm(now.Local);
        }
    }
}
