using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Hud.Core
{
    /// <summary>
    /// One entry as one line of JSON, and back:
    /// {"t":ms,"l":"info","a":"scan","e":"scan.locked","m":"…","f":{…},"d":true}.
    /// "e", "m", "f" and "d" are left out when empty or false. An Id and a Name field are both
    /// written as a string, so both are read back as <see cref="LogFieldKind.Name"/>.
    /// </summary>
    public static class LogLine
    {
        public const int MaxBytes = 2048;

        // Short enough that an area and an event name this long still fit in a line.
        private const int CutHeader = 64;

        /// <summary>
        /// The entry on one line of at most <see cref="MaxBytes"/> UTF-8 bytes. A longer one
        /// loses the end of its message first, then fields from the last one back.
        /// </summary>
        public static string Format(LogEntry e)
        {
            var area = e.Area ?? "";
            var name = e.Event;
            var message = e.Message;
            var fields = e.Fields == null ? 0 : e.Fields.Length;

            var line = Build(e, area, name, message, fields);
            if (Fits(line))
            {
                return line;
            }

            if (!string.IsNullOrEmpty(message))
            {
                // The longest start of the message that fits.
                int low = 0, high = message.Length;
                while (low < high)
                {
                    var middle = (low + high + 1) / 2;
                    if (Fits(Build(e, area, name, Cut(message, middle), fields))) low = middle;
                    else high = middle - 1;
                }

                message = Cut(message, low);
                line = Build(e, area, name, message, fields);
            }

            while (!Fits(line) && fields > 0)
            {
                fields--;
                line = Build(e, area, name, message, fields);
            }

            return Fits(line) ? line : Build(e, Cut(area, CutHeader), Cut(name, CutHeader), message, fields);
        }

        /// <summary>Reads a line made by <see cref="Format"/>. A truncated or damaged one is refused.</summary>
        public static bool TryParse(string line, out LogEntry e)
        {
            e = null;
            if (line == null)
            {
                return false;
            }

            var at = 0;
            if (!Take(line, ref at, '{'))
            {
                return false;
            }

            var entry = new LogEntry();
            bool hasTime = false, hasLevel = false;
            do
            {
                if (!ReadString(line, ref at, out var key) || !Take(line, ref at, ':'))
                {
                    return false;
                }

                bool read;
                switch (key)
                {
                    case "t":
                        read = hasTime = long.TryParse(
                            ReadToken(line, ref at), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out entry.Ms);
                        break;
                    case "l":
                        read = hasLevel = ReadString(line, ref at, out var level) && TryLevel(level, out entry.Level);
                        break;
                    case "a":
                        read = ReadString(line, ref at, out entry.Area);
                        break;
                    case "e":
                        read = ReadString(line, ref at, out entry.Event);
                        break;
                    case "m":
                        read = ReadString(line, ref at, out entry.Message);
                        break;
                    case "f":
                        read = ReadFields(line, ref at, out entry.Fields);
                        break;
                    case "d":
                        var flag = ReadToken(line, ref at);
                        entry.Detailed = flag == "true";
                        read = entry.Detailed || flag == "false";
                        break;
                    default:
                        read = false;
                        break;
                }

                if (!read)
                {
                    return false;
                }
            }
            while (Take(line, ref at, ','));

            if (!Take(line, ref at, '}') || !hasTime || !hasLevel || entry.Area == null)
            {
                return false;
            }

            SkipSpace(line, ref at);
            if (at != line.Length)
            {
                return false;
            }

            e = entry;
            return true;
        }

        private static bool Fits(string line) => Encoding.UTF8.GetByteCount(line) <= MaxBytes;

        /// <summary>At most <paramref name="length"/> characters, never half of a surrogate pair.</summary>
        private static string Cut(string text, int length)
        {
            if (text == null || text.Length <= length)
            {
                return text;
            }

            if (length > 0 && char.IsHighSurrogate(text[length - 1]))
            {
                length--;
            }

            return text.Substring(0, length);
        }

        private static string Build(LogEntry e, string area, string name, string message, int fields)
        {
            var json = new StringBuilder(256);
            json.Append("{\"t\":").Append(e.Ms.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"l\":\"").Append(LevelName(e.Level)).Append('"');
            json.Append(",\"a\":");
            AppendString(json, area);
            if (!string.IsNullOrEmpty(name))
            {
                json.Append(",\"e\":");
                AppendString(json, name);
            }

            if (!string.IsNullOrEmpty(message))
            {
                json.Append(",\"m\":");
                AppendString(json, message);
            }

            if (fields > 0)
            {
                json.Append(",\"f\":{");
                for (var i = 0; i < fields; i++)
                {
                    if (i > 0) json.Append(',');
                    AppendField(json, e.Fields[i]);
                }

                json.Append('}');
            }

            if (e.Detailed)
            {
                json.Append(",\"d\":true");
            }

            return json.Append('}').ToString();
        }

        private static void AppendField(StringBuilder json, LogField field)
        {
            AppendString(json, field.Key);
            json.Append(':');
            switch (field.Kind)
            {
                case LogFieldKind.Num:
                    AppendNumber(json, field.Number);
                    break;
                case LogFieldKind.Flag:
                    json.Append(field.Number != 0 ? "true" : "false");
                    break;
                default:
                    AppendString(json, field.Text);
                    break;
            }
        }

        private static void AppendNumber(StringBuilder json, double value)
        {
            // JSON has no NaN or infinity.
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                json.Append('0');
                return;
            }

            var text = value.ToString("R", CultureInfo.InvariantCulture);
            if (double.Parse(text, CultureInfo.InvariantCulture) != value)
            {
                text = value.ToString("G17", CultureInfo.InvariantCulture);
            }

            json.Append(text);
        }

        private static void AppendString(StringBuilder json, string text)
        {
            json.Append('"');
            var length = text == null ? 0 : text.Length;
            for (var i = 0; i < length; i++)
            {
                var c = text[i];
                if (c == '"' || c == '\\') json.Append('\\').Append(c);
                else if (c == '\n') json.Append("\\n");
                else if (c == '\r') json.Append("\\r");
                else if (c == '\t') json.Append("\\t");
                else if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(text[i + 1]))
                {
                    json.Append(c).Append(text[++i]);
                }
                else if (char.IsControl(c) || char.IsSurrogate(c) || c == '\u2028' || c == '\u2029')
                {
                    json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                }
                else json.Append(c);
            }

            json.Append('"');
        }

        private static string LevelName(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Warn: return "warn";
                case LogLevel.Error: return "error";
                default: return "info";
            }
        }

        private static bool TryLevel(string name, out LogLevel level)
        {
            level = name == "warn" ? LogLevel.Warn : name == "error" ? LogLevel.Error : LogLevel.Info;
            return name == LevelName(level);
        }

        private static void SkipSpace(string line, ref int at)
        {
            while (at < line.Length && char.IsWhiteSpace(line[at])) at++;
        }

        private static bool Take(string line, ref int at, char expected)
        {
            SkipSpace(line, ref at);
            if (at >= line.Length || line[at] != expected)
            {
                return false;
            }

            at++;
            return true;
        }

        /// <summary>A number, true or false: everything up to the next separator.</summary>
        private static string ReadToken(string line, ref int at)
        {
            SkipSpace(line, ref at);
            var start = at;
            while (at < line.Length && line[at] != ',' && line[at] != '}') at++;
            return line.Substring(start, at - start);
        }

        private static bool ReadString(string line, ref int at, out string text)
        {
            text = null;
            if (!Take(line, ref at, '"'))
            {
                return false;
            }

            var read = new StringBuilder();
            while (at < line.Length)
            {
                var c = line[at++];
                if (c == '"')
                {
                    text = read.ToString();
                    return true;
                }

                if (c != '\\')
                {
                    read.Append(c);
                    continue;
                }

                if (at >= line.Length)
                {
                    return false;
                }

                var escape = line[at++];
                switch (escape)
                {
                    case '"':
                    case '\\':
                    case '/':
                        read.Append(escape);
                        break;
                    case 'n':
                        read.Append('\n');
                        break;
                    case 'r':
                        read.Append('\r');
                        break;
                    case 't':
                        read.Append('\t');
                        break;
                    case 'b':
                        read.Append('\b');
                        break;
                    case 'f':
                        read.Append('\f');
                        break;
                    case 'u':
                        if (at + 4 > line.Length || !ushort.TryParse(
                                line.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                        {
                            return false;
                        }

                        read.Append((char)code);
                        at += 4;
                        break;
                    default:
                        return false;
                }
            }

            return false;
        }

        private static bool ReadFields(string line, ref int at, out LogField[] fields)
        {
            fields = Array.Empty<LogField>();
            if (!Take(line, ref at, '{'))
            {
                return false;
            }

            if (Take(line, ref at, '}'))
            {
                return true;
            }

            var read = new List<LogField>();
            do
            {
                if (!ReadString(line, ref at, out var key) || !Take(line, ref at, ':'))
                {
                    return false;
                }

                SkipSpace(line, ref at);
                if (at < line.Length && line[at] == '"')
                {
                    if (!ReadString(line, ref at, out var text))
                    {
                        return false;
                    }

                    read.Add(new LogField(key, LogFieldKind.Name, 0, text));
                    continue;
                }

                var token = ReadToken(line, ref at);
                if (token == "true" || token == "false")
                {
                    read.Add(new LogField(key, LogFieldKind.Flag, token == "true" ? 1 : 0, null));
                }
                else if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    read.Add(new LogField(key, LogFieldKind.Num, number, null));
                }
                else
                {
                    return false;
                }
            }
            while (Take(line, ref at, ','));

            fields = read.ToArray();
            return Take(line, ref at, '}');
        }
    }
}
