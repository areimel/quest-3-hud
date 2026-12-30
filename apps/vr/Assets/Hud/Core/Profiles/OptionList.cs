using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// A widget option that holds several ids, stored as comma-separated text in
    /// <see cref="WidgetPlacement.Options"/>. An empty value means all of them.
    /// </summary>
    public static class OptionList
    {
        /// <summary>
        /// The stored ids that are allowed, in their stored order and spelled as in
        /// <paramref name="allowed"/>. All of them when nothing valid is stored.
        /// </summary>
        public static List<string> Parse(string stored, IReadOnlyList<string> allowed)
        {
            var ids = new List<string>();
            foreach (string part in (stored ?? "").Split(','))
            {
                string id = Find(part.Trim(), allowed);
                if (id != null && !ids.Contains(id)) ids.Add(id);
            }
            if (ids.Count == 0) ids.AddRange(allowed);
            return ids;
        }

        /// <summary>
        /// The value to store once <paramref name="id"/> is switched on or off: ids in the order of
        /// <paramref name="allowed"/>, or "" when all are chosen. The last id cannot be switched off,
        /// and an unknown one changes nothing.
        /// </summary>
        public static string Toggle(string stored, string id, IReadOnlyList<string> allowed)
        {
            string known = Find((id ?? "").Trim(), allowed);
            if (known == null) return stored ?? "";
            var chosen = Parse(stored, allowed);
            if (!chosen.Remove(known)) chosen.Add(known);
            else if (chosen.Count == 0) return stored ?? "";

            var ordered = new List<string>();
            foreach (string candidate in allowed)
                if (chosen.Contains(candidate)) ordered.Add(candidate);
            return ordered.Count == allowed.Count ? "" : string.Join(",", ordered);
        }

        static string Find(string id, IReadOnlyList<string> allowed)
        {
            foreach (string candidate in allowed)
                if (string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase)) return candidate;
            return null;
        }
    }
}
