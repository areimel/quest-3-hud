using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// A view option of a widget that the wearer can change in edit mode. The value is text in
    /// <see cref="WidgetPlacement.Options"/>; a placement without the key has the default.
    /// </summary>
    public sealed class WidgetOption
    {
        public readonly string Key;
        /// <summary>What the wearer reads.</summary>
        public readonly string Name;
        public readonly IReadOnlyList<string> Values;
        /// <summary>The wearer's wording for each of <see cref="Values"/>.</summary>
        public readonly IReadOnlyList<string> Labels;
        /// <summary>Whether several values can be chosen at once (see <see cref="OptionList"/>).</summary>
        public readonly bool Multiple;
        /// <summary>For a multiple option "", which means every value.</summary>
        public readonly string Default;

        WidgetOption(string key, string name, IReadOnlyList<string> values, IReadOnlyList<string> labels,
            bool multiple, string fallback)
        {
            if (values.Count != labels.Count) throw new ArgumentException("A label is needed for every value.");
            Key = key; Name = name; Values = values; Labels = labels; Multiple = multiple; Default = fallback;
        }

        /// <summary>One value out of several; each value is also its label.</summary>
        public static WidgetOption Choice(string key, string name, string defaultValue, params string[] values)
        {
            return new WidgetOption(key, name, values, values, false, defaultValue);
        }

        /// <summary>Any number of values, at least one.</summary>
        public static WidgetOption Many(string key, string name, IReadOnlyList<string> values, IReadOnlyList<string> labels)
        {
            return new WidgetOption(key, name, values, labels, true, "");
        }

        /// <summary>The values in force for a placement; exactly one unless <see cref="Multiple"/>.</summary>
        public List<string> Chosen(WidgetPlacement placement)
        {
            string stored = placement.Option(Key, Default);
            if (Multiple) return OptionList.Parse(stored, Values);
            foreach (string value in Values)
                if (string.Equals(value, stored, StringComparison.OrdinalIgnoreCase)) return new List<string> { value };
            return new List<string> { Default };
        }

        /// <summary>
        /// Chooses a value for a placement, or switches it on or off if <see cref="Multiple"/>. The
        /// default is not stored. False for a value that is not one of <see cref="Values"/>.
        /// </summary>
        public bool Choose(WidgetPlacement placement, string value)
        {
            bool known = false;
            foreach (string allowed in Values) known |= allowed == value;
            if (!known) return false;
            string stored = Multiple ? OptionList.Toggle(placement.Option(Key, ""), value, Values)
                : value == Default ? "" : value;
            if (stored.Length == 0) placement.Options.Remove(Key);
            else placement.Options[Key] = stored;
            return true;
        }
    }
}
