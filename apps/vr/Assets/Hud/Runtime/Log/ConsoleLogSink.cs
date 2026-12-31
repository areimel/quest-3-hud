using System;
using System.Globalization;
using System.Text;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>Copies log entries to Unity's console, which is logcat on the headset.</summary>
    public static class ConsoleLogSink
    {
        /// <summary>Starts every line written here, and every line the app logs straight to Unity.</summary>
        public const string Prefix = "[HUD] ";

        [ThreadStatic] static bool writing;

        /// <summary>True on a thread while it is inside <see cref="Write"/>, so log capture can skip the line.</summary>
        internal static bool Writing { get { return writing; } }

        public static void Write(LogEntry entry)
        {
            string text = Prefix + (entry.Event == null ? entry.Message : Describe(entry));
            bool before = writing;
            writing = true;
            try { Debug.unityLogger.Log(TypeOf(entry.Level), (object)text); }
            finally { writing = before; }
        }

        static LogType TypeOf(LogLevel level)
        {
            if (level == LogLevel.Error) return LogType.Error;
            return level == LogLevel.Warn ? LogType.Warning : LogType.Log;
        }

        /// <summary>The event's name followed by its fields as key=value.</summary>
        static string Describe(LogEntry entry)
        {
            var text = new StringBuilder(entry.Event);
            foreach (var field in entry.Fields)
            {
                text.Append(' ').Append(field.Key).Append('=');
                if (field.Kind == LogFieldKind.Num) text.Append(field.Number.ToString(CultureInfo.InvariantCulture));
                else if (field.Kind == LogFieldKind.Flag) text.Append(field.Number != 0 ? "true" : "false");
                else text.Append(field.Text);
            }
            return text.ToString();
        }
    }
}
