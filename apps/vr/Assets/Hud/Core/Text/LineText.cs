using System;
using System.Collections.Generic;
using System.Text;

namespace Hud.Core
{
    /// <summary>Cleaning and limiting of text that was typed, dictated, synced or written by a model.</summary>
    public static class LineText
    {
        static readonly char[] NewlineChars = { '\r', '\n', '\u0085', '\u2028', '\u2029' };

        /// <summary>One line: each line of the text is trimmed, blank ones dropped, the rest joined by spaces.</summary>
        public static string Joined(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var kept = new List<string>();
            foreach (string part in text.Split(NewlineChars, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = part.Trim();
                if (trimmed.Length > 0) kept.Add(trimmed);
            }
            return Truncate(string.Join(" ", kept), maxLength);
        }

        /// <summary>One line: every CR and LF becomes a space, with the spacing inside otherwise kept.</summary>
        public static string Flat(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            return Truncate(text.Replace('\r', ' ').Replace('\n', ' ').Trim(), maxLength);
        }

        /// <summary>Several lines: line breaks are kept (as "\n") and the text as a whole is trimmed.</summary>
        public static string Block(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string joined = string.Join("\n", text.Replace("\r\n", "\n").Split(NewlineChars));
            return Truncate(joined.Trim(), maxLength);
        }

        public static string Truncate(string text, int maxLength)
        {
            if (text.Length <= maxLength) return text;
            // Do not cut a surrogate pair (for example an emoji) in half.
            int length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            return text.Substring(0, length).TrimEnd();
        }

        /// <summary>
        /// Lowercase (invariant), each run of characters outside a-z and 0-9 as one "-", no "-" at either
        /// end, at most <paramref name="maxLength"/> long; <paramref name="fallback"/> if nothing is left.
        /// The PC app implements the same rule.
        /// </summary>
        public static string Slug(string text, int maxLength, string fallback)
        {
            var slug = new StringBuilder();
            bool gap = false;
            foreach (char c in (text ?? "").ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    if (gap && slug.Length > 0) slug.Append('-');
                    slug.Append(c);
                    gap = false;
                }
                else gap = true;
            }
            if (slug.Length > maxLength) slug.Length = maxLength;
            string result = slug.ToString().TrimEnd('-');
            return result.Length > 0 ? result : fallback;
        }

        /// <summary>
        /// The text itself if free, else with 2, 3, ... appended after <paramref name="separator"/>,
        /// shortening the text so that the whole stays within <paramref name="maxLength"/>.
        /// </summary>
        public static string Unique(string text, string separator, int maxLength, Predicate<string> taken)
        {
            string candidate = text;
            for (int n = 2; taken(candidate); n++)
            {
                string suffix = separator + n;
                candidate = Truncate(text, maxLength - suffix.Length) + suffix;
            }
            return candidate;
        }
    }
}
