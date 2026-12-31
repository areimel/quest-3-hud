using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// The settings panel's page for the session log: how detailed it is, this session's file, the
    /// latest entries, a mark button and a way to delete earlier sessions.
    /// </summary>
    public sealed class LogsSettingsPage : ISettingsPage
    {
        const int PerPage = 6;
        const int ShownFields = 3;
        const int MaxLineChars = 120;       // more than any row holds; SettingsRows cuts to the width
        const long RefreshMs = 500;

        enum Filter { All, Warnings, Errors }

        static readonly string[] RowLabels = { "Detailed logging", "Show" };
        static readonly string[] FilterNames = { "All", "Warnings", "Errors" };
        static readonly string[] PagerNames = { "Older", "Newer", "Mark" };

        readonly HudApp app;
        readonly Action refresh;
        Filter filter;
        int skipped;                // how many newer entries are paged past
        bool clearArmed;
        LogEntry drawnNewest;       // the latest entry there was to show when last drawn
        int seenVersion;
        long checkAt;

        public LogsSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public string Title { get { return "Logs"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return FilterNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return PagerNames; } }

        HudLogService Log { get { return app.Services.Get<HudLogService>(); } }

        /// <summary>Cancels a half-made "Clear old sessions".</summary>
        public void Disarm() { clearArmed = false; }

        /// <summary>
        /// Whether there is something new to draw, asked at most twice a second. Never while an older
        /// page is showing. Detailed entries alone do not count: they would redraw the panel under
        /// the ray all the time.
        /// </summary>
        public bool IsStale(HudTime now)
        {
            var log = Log;
            if (log == null || skipped > 0 || now.UtcMs < checkAt) return false;
            checkAt = now.UtcMs + RefreshMs;
            int version = log.Recent.Version;
            if (version == seenVersion) return false;
            seenVersion = version;
            return Newest(log.Recent) != drawnNewest;
        }

        public List<Action<SettingsRows>> Rows()
        {
            var log = Log;
            if (log == null)
                return new List<Action<SettingsRows>> { rows => rows.Lines("Logging is not running.", "") };

            var list = new List<Action<SettingsRows>>
            {
                rows => rows.Toggle("Detailed logging", log.Detailed, () =>
                {
                    log.Detailed = !log.Detailed;
                    refresh();
                }),
                rows => Session(rows, log),
                rows => rows.Cycle("Show", FilterNames[(int)filter], NextFilter)
            };

            // Two entries a row, so that six do not make every page of the panel much taller.
            var shown = Shown(log.Recent);
            for (int i = 0; i < PerPage; i += 2)
            {
                string first = i < shown.Count ? Line(shown[i]) : "";
                string second = i + 1 < shown.Count ? Line(shown[i + 1]) : "";
                list.Add(rows => rows.Lines(first, second));
            }

            list.Add(Pager);
            list.Add(rows => ClearButton(rows, log));
            return list;
        }

        // ---- Rows ------------------------------------------------------------------------

        void Session(SettingsRows rows, HudLogService log)
        {
            string name = log.FileProblem ? "not saved to a file" : Path.GetFileName(log.SessionFile);
            var recent = log.Recent;
            rows.Lines(name + "  " + (log.SessionBytes + 1023) / 1024 + " KB",
                recent.Count + " entries, " + recent.Warnings + " warnings, " + recent.Errors + " errors");
        }

        void Pager(SettingsRows rows)
        {
            var line = rows.Line();
            rows.Share(line, "Older", () => Turn(PerPage));
            rows.Share(line, "Newer", () => Turn(-PerPage));
            rows.Share(line, "Mark", () =>
            {
                HudLog.Mark();
                skipped = 0;
                refresh();
            });
        }

        // Not a SettingsRows button: that would cancel the confirmation it is asking for.
        void ClearButton(SettingsRows rows, HudLogService log)
        {
            bool armed = clearArmed;
            var button = app.Ui.Button(rows.Line(), armed ? "Sure?" : "Clear old sessions", () =>
            {
                clearArmed = !armed;
                if (armed) log.ClearOldSessions();
                refresh();
            }, armed);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
        }

        // ---- Actions ---------------------------------------------------------------------

        void NextFilter()
        {
            filter = (Filter)(((int)filter + 1) % FilterNames.Length);
            skipped = 0;
            refresh();
        }

        /// <summary>Pages through the entries; positive is towards older ones.</summary>
        void Turn(int step)
        {
            var log = Log;
            int count = 0;
            for (int i = 0; i < log.Recent.Count; i++)
                if (Passes(log.Recent.FromNewest(i))) count++;
            int last = Math.Max(0, count - 1) / PerPage * PerPage;
            skipped = Math.Max(0, Math.Min(skipped + step, last));
            refresh();
        }

        // ---- Entries ---------------------------------------------------------------------

        /// <summary>Detailed entries never show: they would crowd out everything else.</summary>
        bool Passes(LogEntry entry)
        {
            if (entry.Detailed) return false;
            if (filter == Filter.Errors) return entry.Level == LogLevel.Error;
            return filter == Filter.All || entry.Level != LogLevel.Info;
        }

        LogEntry Newest(LogBuffer recent)
        {
            for (int i = 0; i < recent.Count; i++)
            {
                var entry = recent.FromNewest(i);
                if (Passes(entry)) return entry;
            }
            return null;
        }

        /// <summary>The page of entries to draw, newest first.</summary>
        List<LogEntry> Shown(LogBuffer recent)
        {
            var shown = new List<LogEntry>(PerPage);
            drawnNewest = Newest(recent);
            int past = 0;
            for (int i = 0; i < recent.Count && shown.Count < PerPage; i++)
            {
                var entry = recent.FromNewest(i);
                if (Passes(entry) && past++ >= skipped) shown.Add(entry);
            }
            return shown;
        }

        static string Line(LogEntry entry)
        {
            var time = DateTimeOffset.FromUnixTimeMilliseconds(entry.Ms).ToLocalTime();
            var text = new StringBuilder(time.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            text.Append("  ").Append(entry.Area).Append("  ");
            if (entry.Event == null)
            {
                string message = entry.Message ?? "";
                int end = message.IndexOf('\n');
                text.Append(end < 0 ? message : message.Substring(0, end).TrimEnd('\r'));
            }
            else
            {
                text.Append(entry.Event);
                for (int i = 0; i < entry.Fields.Length && i < ShownFields; i++)
                    text.Append(' ').Append(entry.Fields[i].Key).Append('=').Append(Value(entry.Fields[i]));
            }
            if (text.Length > MaxLineChars) text.Length = MaxLineChars;
            return text.ToString();
        }

        static string Value(LogField field)
        {
            if (field.Kind == LogFieldKind.Num) return field.Number.ToString("0.##", CultureInfo.InvariantCulture);
            if (field.Kind == LogFieldKind.Flag) return field.Number != 0 ? "true" : "false";
            return field.Text;
        }
    }
}
