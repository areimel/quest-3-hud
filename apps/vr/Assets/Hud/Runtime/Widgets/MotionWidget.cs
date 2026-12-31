using Hud.Core;
using TMPro;

namespace Hud
{
    /// <summary>Speed over the ground and the day's steps, from the paired phone.</summary>
    public sealed class MotionWidget : PhoneReadingsWidget
    {
        TMP_Text speed, steps, since;
        long shownMinute;
        bool shown24;

        protected override void BuildReadings()
        {
            float line = Ui.FontSize(TextStyle.Small) * LineRatio;
            float rows = Ui.FontSize(TextStyle.Value) + 2f * line;
            var column = Ui.Column(Root, SpacingFor(rows), Anchor);
            var row = Ui.Row(column, 2f * Ui.Theme.Gap, Anchor);
            speed = Figure(row, "speed", "km/h");
            steps = Figure(row, "steps", "steps");
            // Always shown: today's count may have begun after midnight.
            since = ValueLabel(column, "since", TextStyle.Small);
        }

        TMP_Text Figure(UnityEngine.Transform row, string what, string caption)
        {
            var readout = Ui.Readout(row, caption, TextStyle.Value, Align);
            readout.Value.name = "Value " + what;
            Tighten(readout.Value);
            return readout.Value;
        }

        protected override bool IsOutdated(HudTime now)
        {
            return now.UtcMs / 60000 != shownMinute || State.Use24Hour != shown24;
        }

        protected override void Show(PhoneSnapshot latest, HudTime now)
        {
            shownMinute = now.UtcMs / 60000;
            shown24 = State.Use24Hour;
            var location = PhoneMonitor.IsFixOld(latest.Location, now.UtcMs) ? null : latest.Location;
            var counted = latest.Steps;
            speed.text = PhoneFormat.SpeedKmh(location != null ? location.SpeedMps : null);
            steps.text = PhoneFormat.Steps(counted != null ? counted.Today : null);
            since.text = PhoneFormat.StepsLine(counted, now.Local, State.Use24Hour);
        }
    }
}
