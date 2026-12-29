using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>One line of a note list: plain text or a tick-box item.</summary>
    public sealed class NoteLine
    {
        private string _text = "";

        public string Text
        {
            get { return _text; }
            set { _text = value ?? ""; }
        }

        public bool IsCheckbox { get; set; }

        public bool Done { get; set; }
    }

    /// <summary>A named list of lines.</summary>
    public sealed class NoteList
    {
        private string _name = "";
        private List<NoteLine> _lines = new List<NoteLine>();

        public string Name
        {
            get { return _name; }
            set { _name = value ?? ""; }
        }

        public List<NoteLine> Lines
        {
            get { return _lines; }
            set { _lines = value ?? new List<NoteLine>(); }
        }
    }

    /// <summary>All note lists, persisted as JSON and shared by every HUD profile.</summary>
    public sealed class NotesBook
    {
        public const int MaxLinesPerList = 30;
        public const int MaxLineLength = 80;

        private const int MaxNameLength = 24;
        private const string FallbackListName = "To-do";

        private static readonly char[] NewlineChars = { '\r', '\n', '\u0085', '\u2028', '\u2029' };

        private List<NoteList> _lists = new List<NoteList>();

        public List<NoteList> Lists
        {
            get { return _lists; }
            set { _lists = value ?? new List<NoteList>(); }
        }

        public static NotesBook CreateDefault()
        {
            var book = new NotesBook();

            var bench = book.GetOrCreate("Bench");
            bench.Lines.Add(new NoteLine { Text = "Iron: 350 C for leaded solder" });
            bench.Lines.Add(new NoteLine { Text = "Check polarity before power", IsCheckbox = true });
            bench.Lines.Add(new NoteLine { Text = "Unplug iron when done", IsCheckbox = true });

            var todo = book.GetOrCreate(FallbackListName);
            todo.Lines.Add(new NoteLine { Text = "Reply to messages", IsCheckbox = true });
            todo.Lines.Add(new NoteLine { Text = "Drink some water", IsCheckbox = true });
            todo.Lines.Add(new NoteLine { Text = "Top task first" });

            return book;
        }

        /// <summary>Case-insensitive lookup that creates an empty list when missing.</summary>
        public NoteList GetOrCreate(string name)
        {
            var cleaned = CleanName(name);
            if (cleaned.Length == 0)
            {
                cleaned = FallbackListName;
            }

            var list = Find(cleaned);
            if (list == null)
            {
                list = new NoteList { Name = cleaned };
                Lists.Add(list);
            }

            return list;
        }

        public bool AddLine(string listName, string text, bool isCheckbox)
        {
            var list = Find(listName);
            var cleaned = CleanLine(text);
            if (list == null || cleaned.Length == 0 || list.Lines.Count >= MaxLinesPerList)
            {
                return false;
            }

            list.Lines.Add(new NoteLine { Text = cleaned, IsCheckbox = isCheckbox });
            return true;
        }

        /// <summary>Replaces a line's text; blank text deletes the line.</summary>
        public bool EditLine(string listName, int index, string text)
        {
            var list = Find(listName);
            var line = LineAt(list, index);
            if (line == null)
            {
                return false;
            }

            var cleaned = CleanLine(text);
            if (cleaned.Length == 0)
            {
                list.Lines.RemoveAt(index);
            }
            else
            {
                line.Text = cleaned;
            }

            return true;
        }

        public bool ToggleLine(string listName, int index)
        {
            var line = LineAt(Find(listName), index);
            if (line == null || !line.IsCheckbox)
            {
                return false;
            }

            line.Done = !line.Done;
            return true;
        }

        public bool RemoveLine(string listName, int index)
        {
            var list = Find(listName);
            if (LineAt(list, index) == null)
            {
                return false;
            }

            list.Lines.RemoveAt(index);
            return true;
        }

        /// <summary>Removes ticked checkbox lines and returns how many were removed.</summary>
        public int ClearDone(string listName)
        {
            var list = Find(listName);
            if (list == null)
            {
                return 0;
            }

            return list.Lines.RemoveAll(line => line != null && line.IsCheckbox && line.Done);
        }

        public bool AddList(string name)
        {
            var cleaned = CleanName(name);
            if (cleaned.Length == 0 || Find(cleaned) != null)
            {
                return false;
            }

            Lists.Add(new NoteList { Name = cleaned });
            return true;
        }

        public bool RemoveList(string name)
        {
            var list = Find(name);
            if (list == null || Lists.Count <= 1)
            {
                return false;
            }

            return Lists.Remove(list);
        }

        public bool RenameList(string from, string to)
        {
            var list = Find(from);
            var cleaned = CleanName(to);
            if (list == null || cleaned.Length == 0)
            {
                return false;
            }

            // Changing only the letter case of a list's own name is allowed.
            var clash = Find(cleaned);
            if (clash != null && clash != list)
            {
                return false;
            }

            list.Name = cleaned;
            return true;
        }

        public List<string> ListNames()
        {
            var names = new List<string>(Lists.Count);
            foreach (var list in Lists)
            {
                if (list != null)
                {
                    names.Add(list.Name);
                }
            }

            return names;
        }

        private NoteList Find(string name)
        {
            var cleaned = CleanName(name);
            if (cleaned.Length == 0)
            {
                return null;
            }

            foreach (var list in Lists)
            {
                if (list != null && string.Equals(list.Name, cleaned, StringComparison.OrdinalIgnoreCase))
                {
                    return list;
                }
            }

            return null;
        }

        private static NoteLine LineAt(NoteList list, int index)
        {
            if (list == null || index < 0 || index >= list.Lines.Count)
            {
                return null;
            }

            return list.Lines[index];
        }

        private static string CleanName(string name)
        {
            return Truncate(CleanSingleLine(name), MaxNameLength);
        }

        private static string CleanLine(string text)
        {
            return Truncate(CleanSingleLine(text), MaxLineLength);
        }

        private static string CleanSingleLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "";
            }

            var parts = text.Split(NewlineChars, StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>(parts.Length);
            foreach (var part in parts)
            {
                var trimmed = part.Trim();
                if (trimmed.Length > 0)
                {
                    kept.Add(trimmed);
                }
            }

            return string.Join(" ", kept);
        }

        private static string Truncate(string text, int maxLength)
        {
            if (text.Length <= maxLength)
            {
                return text;
            }

            // Do not cut a surrogate pair (for example an emoji) in half.
            var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            return text.Substring(0, length).TrimEnd();
        }
    }
}
