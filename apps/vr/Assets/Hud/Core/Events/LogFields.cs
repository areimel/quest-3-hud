using System;

namespace Hud.Core
{
    /// <summary>What a logged value is. There is deliberately no free text.</summary>
    public enum LogFieldKind
    {
        Num,
        Flag,
        Id,
        Name
    }

    /// <summary>One key and value of a log entry.</summary>
    public readonly struct LogField
    {
        public readonly string Key;
        public readonly LogFieldKind Kind;

        /// <summary>The value of a Num, or 0 or 1 for a Flag.</summary>
        public readonly double Number;

        /// <summary>The value of an Id or a Name, else empty.</summary>
        public readonly string Text;

        public LogField(string key, LogFieldKind kind, double number, string text)
        {
            Key = key;
            Kind = kind;
            Number = number;
            Text = text ?? "";
        }
    }

    /// <summary>
    /// The fields an event describes itself with. Text is cut and flattened to one line. One instance
    /// is reused: call <see cref="Clear"/> between events. Fields past <see cref="MaxFields"/> are dropped.
    /// </summary>
    public sealed class LogFields
    {
        public const int MaxFields = 12;
        public const int MaxId = 64;
        public const int MaxName = 80;

        private readonly LogField[] _items = new LogField[MaxFields];

        public int Count { get; private set; }

        /// <summary>How many fields did not fit since the last <see cref="Clear"/>.</summary>
        public int Dropped { get; private set; }

        public LogField this[int i]
        {
            get
            {
                if (i < 0 || i >= Count) throw new ArgumentOutOfRangeException(nameof(i));
                return _items[i];
            }
        }

        /// <summary>NaN and infinity are stored as 0, because JSON has neither.</summary>
        public LogFields Num(string key, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) value = 0;
            return Add(new LogField(key, LogFieldKind.Num, value, ""));
        }

        public LogFields Flag(string key, bool value) =>
            Add(new LogField(key, LogFieldKind.Flag, value ? 1 : 0, ""));

        public LogFields Id(string key, string value) =>
            Add(new LogField(key, LogFieldKind.Id, 0, Clean(value, MaxId)));

        public LogFields Name(string key, string value) =>
            Add(new LogField(key, LogFieldKind.Name, 0, Clean(value, MaxName)));

        public void Clear()
        {
            Array.Clear(_items, 0, Count);
            Count = 0;
            Dropped = 0;
        }

        private LogFields Add(LogField field)
        {
            if (Count < MaxFields) _items[Count++] = field;
            else Dropped++;
            return this;
        }

        /// <summary>Returns the string itself when it needs no change, so the usual case allocates nothing.</summary>
        private static string Clean(string value, int max)
        {
            if (value == null) return "";

            int length = Math.Min(value.Length, max);
            // Do not cut a surrogate pair in half.
            if (length < value.Length && char.IsHighSurrogate(value[length - 1])) length--;

            for (int i = 0; i < length; i++)
            {
                if (!Breaks(value[i])) continue;

                char[] chars = value.ToCharArray(0, length);
                for (int j = i; j < length; j++)
                {
                    if (Breaks(chars[j])) chars[j] = ' ';
                }
                return new string(chars);
            }

            return length == value.Length ? value : value.Substring(0, length);
        }

        /// <summary>Control characters, and the two Unicode line breaks that are not among them.</summary>
        private static bool Breaks(char c) => char.IsControl(c) || c == '\u2028' || c == '\u2029';
    }
}
