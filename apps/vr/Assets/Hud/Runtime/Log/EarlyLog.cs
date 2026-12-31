using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Takes what is logged while no <see cref="HudLogService"/> runs: the app loads its saved data
    /// before it makes its services. Each entry goes to the console at once and is held, up to
    /// <see cref="Max"/>, for the next service to put in its file.
    /// </summary>
    public sealed class EarlyLog : ILogSink
    {
        public const int Max = 200;

        public static readonly EarlyLog Instance = new EarlyLog();

        readonly List<LogEntry> held = new List<LogEntry>();

        EarlyLog() { }

        /// <summary>May be called from any thread.</summary>
        public void Write(LogEntry entry)
        {
            ConsoleLogSink.Write(entry);
            lock (held)
            {
                if (held.Count < Max) held.Add(entry);
            }
        }

        /// <summary>Hands over what was held, oldest first, and forgets it.</summary>
        public void Drain(Action<LogEntry> into)
        {
            LogEntry[] entries;
            lock (held)
            {
                entries = held.ToArray();
                held.Clear();
            }
            for (int i = 0; i < entries.Length; i++) into(entries[i]);
        }
    }
}
