using System;

namespace Hud.Core
{
    /// <summary>
    /// The latest <see cref="Capacity"/> entries, for showing in the app. Thread-safe.
    /// <see cref="Warnings"/> and <see cref="Errors"/> count every entry ever written, including
    /// those the ring has since dropped.
    /// </summary>
    public sealed class LogBuffer : ILogSink
    {
        public const int Capacity = 500;

        private readonly object _gate = new object();
        private readonly LogEntry[] _ring = new LogEntry[Capacity];
        private int _next, _count, _version, _warnings, _errors;

        public int Count
        {
            get { lock (_gate) return _count; }
        }

        /// <summary>Goes up with every write, so a reader can tell that something changed.</summary>
        public int Version
        {
            get { lock (_gate) return _version; }
        }

        public int Warnings
        {
            get { lock (_gate) return _warnings; }
        }

        public int Errors
        {
            get { lock (_gate) return _errors; }
        }

        public void Write(LogEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            lock (_gate)
            {
                _ring[_next] = entry;
                _next = (_next + 1) % Capacity;
                _count = Math.Min(_count + 1, Capacity);
                _version++;
                if (entry.Level == LogLevel.Warn) _warnings++;
                if (entry.Level == LogLevel.Error) _errors++;
            }
        }

        /// <summary>The entry written <paramref name="index"/> writes before the latest; 0 is the latest.</summary>
        public LogEntry FromNewest(int index)
        {
            lock (_gate)
            {
                if (index < 0 || index >= _count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return _ring[(_next - 1 - index + Capacity) % Capacity];
            }
        }
    }
}
