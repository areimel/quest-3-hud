using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>How session log files are named and how many are kept.</summary>
    public static class LogRetention
    {
        public const int KeepSessions = 10;
        public const long DetailedLimitBytes = 8L * 1024 * 1024;

        private const string Prefix = "session-";
        private const string Suffix = ".jsonl";

        // session-YYYYMMDD-HHMMSS.jsonl, with '0' standing for any digit.
        private const string Shape = Prefix + "00000000-000000" + Suffix;

        /// <summary>
        /// The session files to delete: all but the newest <see cref="KeepSessions"/>, oldest
        /// first. Names of any other shape are left alone.
        /// </summary>
        public static List<string> ToDelete(IReadOnlyList<string> sessionFileNames)
        {
            var sessions = new List<string>();
            for (var i = 0; i < sessionFileNames.Count; i++)
            {
                if (IsSession(sessionFileNames[i]))
                {
                    sessions.Add(sessionFileNames[i]);
                }
            }

            // The time is in the name, so name order is age order.
            sessions.Sort(StringComparer.Ordinal);
            var excess = Math.Max(0, sessions.Count - KeepSessions);
            return sessions.GetRange(0, excess);
        }

        public static string FileName(DateTime localStart) =>
            Prefix + localStart.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + Suffix;

        private static bool IsSession(string name)
        {
            if (name == null || name.Length != Shape.Length)
            {
                return false;
            }

            for (var i = 0; i < Shape.Length; i++)
            {
                var matches = Shape[i] == '0' ? name[i] >= '0' && name[i] <= '9' : name[i] == Shape[i];
                if (!matches)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
