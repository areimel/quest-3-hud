using System;
using System.Text;

namespace Hud.Core
{
    /// <summary>
    /// The app's one way to log. It may be called from any thread. Until <see cref="Use"/> gives
    /// it a sink, every call does nothing.
    /// </summary>
    public static class HudLog
    {
        private const int StackLines = 8;
        private const string MarkName = "mark";

        /// <summary>Whether entries marked as detailed are built at all.</summary>
        public static bool Detailed;

        private static readonly object Gate = new object();
        private static readonly LogFields Shared = new LogFields();
        private static ILogSink _sink;
        private static Func<long> _clockMs;
        private static int _marks;

        /// <summary>Sets where entries go and what time it is, and starts the marks again.</summary>
        /// <param name="sink">Null drops everything.</param>
        public static void Use(ILogSink sink, Func<long> clockMs)
        {
            lock (Gate)
            {
                _sink = sink;
                _clockMs = clockMs;
                _marks = 0;
            }
        }

        public static void Info(string area, string message) => Text(LogLevel.Info, area, message);

        public static void Warn(string area, string message) => Text(LogLevel.Warn, area, message);

        public static void Error(string area, string message) => Text(LogLevel.Error, area, message);

        /// <summary>Logs the exception's type, its message and the first lines of its stack.</summary>
        public static void Error(string area, Exception e)
        {
            if (_sink == null || e == null)
            {
                return;
            }

            Text(LogLevel.Error, area, Describe(e));
        }

        /// <summary>
        /// Logs an event under the area named by the part of its name before the first dot. A
        /// detailed event is not even described while <see cref="Detailed"/> is off.
        /// </summary>
        public static void Event<T>(in T e, bool detailed = false) where T : struct, IHudEvent
        {
            if (detailed && !Detailed)
            {
                return;
            }

            ILogSink sink;
            LogEntry entry;
            lock (Gate)
            {
                sink = _sink;
                if (sink == null)
                {
                    return;
                }

                var name = e.Name;
                Shared.Clear();
                e.Describe(Shared);
                entry = NewEntry(LogLevel.Info, AreaOf(name));
                entry.Event = name;
                entry.Fields = CopyShared();
                entry.Detailed = detailed;
            }

            sink.Write(entry);
        }

        /// <summary>
        /// Writes a numbered "mark" event, to find a moment again in the log. Returns its number,
        /// or 0 when there is no sink.
        /// </summary>
        public static int Mark()
        {
            ILogSink sink;
            LogEntry entry;
            int number;
            lock (Gate)
            {
                sink = _sink;
                if (sink == null)
                {
                    return 0;
                }

                number = ++_marks;
                Shared.Clear();
                Shared.Num("n", number);
                entry = NewEntry(LogLevel.Info, MarkName);
                entry.Event = MarkName;
                entry.Fields = CopyShared();
            }

            sink.Write(entry);
            return number;
        }

        private static void Text(LogLevel level, string area, string message)
        {
            ILogSink sink;
            LogEntry entry;
            lock (Gate)
            {
                sink = _sink;
                if (sink == null)
                {
                    return;
                }

                entry = NewEntry(level, area);
                entry.Message = message;
            }

            sink.Write(entry);
        }

        private static LogEntry NewEntry(LogLevel level, string area) =>
            new LogEntry { Ms = _clockMs == null ? 0 : _clockMs(), Level = level, Area = area };

        private static LogField[] CopyShared()
        {
            if (Shared.Count == 0)
            {
                return Array.Empty<LogField>();
            }

            var copy = new LogField[Shared.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                copy[i] = Shared[i];
            }

            return copy;
        }

        private static string AreaOf(string name)
        {
            if (name == null)
            {
                return "";
            }

            var dot = name.IndexOf('.');
            return dot < 0 ? name : name.Substring(0, dot);
        }

        private static string Describe(Exception e)
        {
            var text = new StringBuilder();
            text.Append(e.GetType().Name).Append(": ").Append(e.Message);
            var stack = e.StackTrace;
            if (!string.IsNullOrEmpty(stack))
            {
                var lines = stack.Split('\n');
                for (var i = 0; i < lines.Length && i < StackLines; i++)
                {
                    text.Append('\n').Append(lines[i].TrimEnd('\r'));
                }
            }

            return text.ToString();
        }
    }
}
