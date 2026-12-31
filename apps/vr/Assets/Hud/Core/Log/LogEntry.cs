using System;

namespace Hud.Core
{
    public enum LogLevel
    {
        Info,
        Warn,
        Error
    }

    /// <summary>One thing that happened: either an event with fields, or a plain message.</summary>
    public sealed class LogEntry
    {
        /// <summary>Wall-clock time in milliseconds.</summary>
        public long Ms;

        public LogLevel Level;

        /// <summary>The part of the app it came from: "scan", "link", "app", "unity"…</summary>
        public string Area;

        /// <summary>The event's name, or null for a message.</summary>
        public string Event;

        /// <summary>The message, or null for an event.</summary>
        public string Message;

        /// <summary>The event's fields; may be empty.</summary>
        public LogField[] Fields = Array.Empty<LogField>();

        /// <summary>Only written while detailed logging is on.</summary>
        public bool Detailed;
    }

    /// <summary>Where entries go. It may be called from any thread.</summary>
    public interface ILogSink
    {
        void Write(LogEntry entry);
    }
}
