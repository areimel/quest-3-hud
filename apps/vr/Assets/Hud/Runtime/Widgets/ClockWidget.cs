using System.Globalization;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>Time, weekday and date from the device clock, over a scale of the hour where there is
    /// room for one.</summary>
    public sealed class ClockWidget : WidgetBase
    {
        /// <summary>Line height as a share of font size, for the fonts the themes ship.</summary>
        const float LineRatio = 1.3f;
        /// <summary>Five minutes a step, with a long tick each quarter of an hour.</summary>
        const int HourSteps = 12, QuarterSteps = 3;

        HudReadout clock;
        HudTicks hour;    // null where there is no height for it
        int shownMinute;
        bool shown24;

        protected override void Build()
        {
            shownMinute = -1;
            var column = Ui.Column(Root, Ui.Theme.Gap, global::Hud.Ui.AnchorFor(Ctx.Section));
            bool strip = Ctx.Size == SlotSize.Strip;
            clock = Ui.Readout(column, "", strip ? TextStyle.Value : TextStyle.Hero,
                global::Hud.Ui.AlignFor(Ctx.Section), strip);
            BuildHour(column, strip);
        }

        /// <summary>The minute marked on a scale under the time, or under the whole line of a strip.</summary>
        void BuildHour(RectTransform column, bool strip)
        {
            hour = null;
            float thickness = Ui.Theme.Gap;
            float needed = strip
                ? Ui.FontSize(TextStyle.Value) * LineRatio + Ui.Theme.Gap + thickness
                : Ui.FontSize(TextStyle.Hero) + Ui.FontSize(TextStyle.Small) * LineRatio + thickness;
            if (Ctx.ContentSize.y < needed) return;

            float length = clock.Value.GetPreferredValues("00:00").x;
            if (strip) length += Ui.Theme.Gap + clock.Caption.GetPreferredValues("Wed 30 Dec").x;
            else
            {
                // Figures have no descenders, so their line gives up the height the scale needs.
                clock.Value.overflowMode = TextOverflowModes.Overflow;
                global::Hud.Ui.Layout(clock.Value, height: Ui.FontSize(TextStyle.Hero));
            }

            // Held in a row, so that a column does not stretch the scale across the whole widget.
            var holder = Ui.Row(strip ? column : clock.Root, 0f, global::Hud.Ui.AnchorFor(Ctx.Section));
            if (!strip) holder.SetSiblingIndex(clock.Value.transform.GetSiblingIndex() + 1);
            hour = Ui.Ruler(holder, false, length, thickness, HourSteps, QuarterSteps);
        }

        public override void Tick(HudTime now)
        {
            int minute = now.Local.Hour * 60 + now.Local.Minute;
            if (minute == shownMinute && shown24 == State.Use24Hour) return;
            shownMinute = minute;
            shown24 = State.Use24Hour;

            clock.Value.text = ClockFormat.Time(now.Local, State.Use24Hour);
            string date = now.Local.ToString("ddd d MMM", CultureInfo.InvariantCulture);
            if (hour != null) hour.Mark(now.Local.Minute / 60f);
            clock.Caption.text = State.Use24Hour ? date : date + ", " + ClockFormat.AmPm(now.Local);
        }
    }
}
