using Hud.Core;
using TMPro;

namespace Hud
{
    /// <summary>One reading's figure and alert mark, shared by the resource skins.</summary>
    sealed class ReadingText
    {
        readonly string id;
        readonly TMP_Text value, mark;
        readonly bool stacked;
        float? shownValue, shownFraction;
        bool written;

        /// <param name="mark">Shown while the reading is high, so that colour is not the only cue.
        /// Null for a reading that is never high.</param>
        /// <param name="stacked">Puts the unit of a rate on a second line.</param>
        public ReadingText(string id, TMP_Text value, TMP_Text mark, bool stacked = false)
        {
            this.id = id;
            this.value = value;
            this.mark = mark;
            this.stacked = stacked;
            if (mark != null) mark.gameObject.SetActive(false);
        }

        /// <summary>Writes the figure and returns the reading, or null if the snapshot lacks it.</summary>
        public ResourceReading Show(Ui ui, ResourceSnapshot snapshot, out bool high)
        {
            var reading = snapshot.Find(id);
            float? now = reading != null ? reading.Value : null;
            float? fraction = reading != null ? reading.Fraction : null;
            if (!written || now != shownValue || fraction != shownFraction)
            {
                written = true;
                shownValue = now;
                shownFraction = fraction;
                string text = ResourceFormat.Value(reading);
                value.text = stacked ? text.Replace(' ', '\n') : text;
            }
            high = reading != null && reading.Level == ResourceLevel.High;
            ui.SetAlert(value, high, mark);
            return reading;
        }
    }
}
