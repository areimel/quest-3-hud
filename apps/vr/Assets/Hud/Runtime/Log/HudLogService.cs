using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The session log. It takes every event on the app's bus, everything sent to <see cref="HudLog"/>
    /// and Unity's own log, keeps the latest entries in memory and writes each to this session's file.
    /// </summary>
    public sealed class HudLogService : IHudService, IHudEventSink, ILogSink, IDisposable
    {
        const string DetailedPref = "hud.log.detailed";
        const string UnityArea = "unity";
        const string OwnArea = "log";
        const string SessionPattern = "session-*.jsonl";
        const int StackLines = 8;

        /// <summary>The service <see cref="HudLog"/> writes to.</summary>
        static HudLogService current;
        [ThreadStatic] static bool capturing;

        readonly HudApp app;
        readonly string folder;
        readonly FileLogSink file;
        readonly HudLogService previous;
        readonly IDisposable subscription;
        readonly Action<string, Exception> fault;
        readonly bool openFailed;
        bool detailed, disposed;
        HudInput input;     // set on the first tick: services are made before the app's input
        int problemTold, limitTold;

        /// <param name="app">Null leaves the service unconnected to an app, for tests.</param>
        /// <param name="folder">Where the session files go; null for <see cref="HudStorage.LogsDir"/>.</param>
        public HudLogService(HudApp app, string folder = null)
        {
            this.app = app;
            this.folder = folder ?? HudStorage.LogsDir;
            SessionFile = OpenFolder(this.folder);
            file = new FileLogSink(SessionFile);
            openFailed = file.Problem;

            detailed = PlayerPrefs.GetInt(DetailedPref, Debug.isDebugBuild ? 1 : 0) != 0;
            previous = current;
            Register(this);

            if (app != null && app.Events != null)
            {
                subscription = app.Events.SubscribeAll(this);
                fault = OnFault;
                app.Events.Fault = fault;
                app.PauseChanged += OnPause;
            }
            Application.logMessageReceivedThreaded += OnUnityLog;

            TellProblem();
            HudLog.Event(new AppStarted(Application.version, Debug.isDebugBuild, SystemInfo.deviceModel,
                SystemInfo.operatingSystem, DetectorModel.Shared.Resource, DetectorBudget.Shared.Layers,
                DetectorBudget.Shared.Milliseconds));
            // What the app said before this service existed. A service made without an app is a test's.
            if (app != null) EarlyLog.Instance.Drain(Keep);
        }

        /// <summary>
        /// Makes <see cref="HudLog"/> work before the service exists: the app calls this first of all.
        /// </summary>
        public static void Prepare()
        {
            if (current == null) Register(null);
        }

        /// <summary>Takes an entry that the console has already shown.</summary>
        void Keep(LogEntry entry)
        {
            Recent.Write(entry);
            file.Enqueue(LogLine.Format(entry));
        }

        /// <summary>The latest entries.</summary>
        public LogBuffer Recent { get; } = new LogBuffer();

        /// <summary>The path of this session's file, whether or not it could be opened.</summary>
        public string SessionFile { get; }

        public long SessionBytes { get { return file.Bytes; } }

        /// <summary>The file could not be opened or written; entries are only kept in memory.</summary>
        public bool FileProblem { get { return file.Problem; } }

        /// <summary>Past this size detailed entries are no longer written to the file. Settable for tests.</summary>
        public long DetailedLimitBytes { get; set; } = LogRetention.DetailedLimitBytes;

        /// <summary>Whether detailed entries are made at all. Kept between sessions.</summary>
        public bool Detailed
        {
            get { return detailed; }
            set
            {
                detailed = value;
                PlayerPrefs.SetInt(DetailedPref, value ? 1 : 0);
                HudLog.Detailed = value;
            }
        }

        /// <summary>May be called from any thread.</summary>
        public void Write(LogEntry entry)
        {
            Recent.Write(entry);
            // Unity's lines are in the console already, and detailed events would swamp logcat.
            if (entry.Area != UnityArea && (entry.Event == null || !entry.Detailed)) ConsoleLogSink.Write(entry);

            TellProblem();
            if (entry.Detailed && file.Bytes >= DetailedLimitBytes)
            {
                if (Interlocked.Exchange(ref limitTold, 1) == 0)
                    Warn("The log reached its size limit for detailed entries; no more of them are written to the file.");
                return;
            }
            file.Enqueue(LogLine.Format(entry));
        }

        public void On<T>(in T e) where T : struct, IHudEvent { HudLog.Event(in e); }

        /// <summary>Raised once a frame, for what shows the log.</summary>
        public event Action<HudTime> Ticked;

        public void Tick(HudTime now)
        {
            if (input == null && app != null && app.Input != null)
            {
                input = app.Input;
                input.DevMarkPressed += OnMark;
            }
            Ticked?.Invoke(now);
        }

        void OnMark()
        {
            int number = HudLog.Mark();
            app.Alerts.Notify("Mark " + number);
        }

        /// <summary>Blocks until everything written so far is on disk.</summary>
        public void Flush() { file.Flush(); }

        /// <summary>Deletes every session file but this one's. Returns how many went.</summary>
        public int ClearOldSessions()
        {
            string own = Path.GetFileName(SessionFile);
            int deleted = 0;
            foreach (string name in SessionNames(folder))
                if (name != own && Delete(Path.Combine(folder, name))) deleted++;
            return deleted;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (input != null) input.DevMarkPressed -= OnMark;
            Application.logMessageReceivedThreaded -= OnUnityLog;
            if (app != null && app.Events != null)
            {
                app.PauseChanged -= OnPause;
                if (subscription != null) subscription.Dispose();
                if (app.Events.Fault == fault) app.Events.Fault = null;
            }
            // HudLog goes back to the service this one took over from, if that one still runs.
            if (current == this) Register(previous != null && !previous.disposed ? previous : null);
            file.Dispose();
        }

        static void Register(HudLogService service)
        {
            current = service;
            if (service == null)
            {
                HudLog.Use(EarlyLog.Instance, Clock);
                return;
            }
            HudLog.Detailed = service.detailed;
            HudLog.Use(service, Clock);
        }

        static long Clock() { return HudTime.Now.UtcMs; }

        void OnPause(bool paused)
        {
            if (paused) Flush();
        }

        void OnFault(string name, Exception e)
        {
            HudLog.Error("events", "A subscriber of " + name + " threw " + e.GetType().Name + ": " + e.Message
                + FirstLines(e.StackTrace));
        }

        /// <summary>Takes Unity's own lines into the log. Runs on whichever thread logged.</summary>
        void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (capturing || ConsoleLogSink.Writing || condition == null) return;
            if (condition.StartsWith(ConsoleLogSink.Prefix, StringComparison.Ordinal)) return;

            var level = type == LogType.Log ? LogLevel.Info : type == LogType.Warning ? LogLevel.Warn : LogLevel.Error;
            capturing = true;
            try
            {
                Write(new LogEntry
                {
                    Ms = Clock(),
                    Level = level,
                    Area = UnityArea,
                    Message = level == LogLevel.Error ? condition + FirstLines(stackTrace) : condition
                });
            }
            finally { capturing = false; }
        }

        /// <summary>Says once that the file is not being written.</summary>
        void TellProblem()
        {
            if (!file.Problem || Interlocked.Exchange(ref problemTold, 1) != 0) return;
            Warn("The session log could not be " + (openFailed ? "opened" : "written")
                + "; keeping the last 500 entries in memory only.");
        }

        /// <summary>The service's own warnings, which go to it even when HudLog has another sink.</summary>
        void Warn(string message)
        {
            Write(new LogEntry { Ms = Clock(), Level = LogLevel.Warn, Area = OwnArea, Message = message });
        }

        /// <summary>The first lines of a stack trace, each on a new line.</summary>
        static string FirstLines(string stack)
        {
            if (string.IsNullOrEmpty(stack)) return "";
            var text = new StringBuilder();
            var lines = stack.TrimEnd().Split('\n');
            for (int i = 0; i < lines.Length && i < StackLines; i++) text.Append('\n').Append(lines[i].TrimEnd('\r'));
            return text.ToString();
        }

        /// <summary>
        /// Makes the folder, prunes old sessions and returns the path for the new one. Pruning comes
        /// before the new file exists but counts it, so <see cref="LogRetention.KeepSessions"/> - 1
        /// old files stay and the new one makes up the number.
        /// </summary>
        static string OpenFolder(string folder)
        {
            try { Directory.CreateDirectory(folder); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            // Two sessions in one second: take the next free second, as the name has no room for more.
            DateTime start = DateTime.Now;
            string name = LogRetention.FileName(start);
            while (File.Exists(Path.Combine(folder, name)))
            {
                start = start.AddSeconds(1);
                name = LogRetention.FileName(start);
            }

            var names = SessionNames(folder);
            names.Add(name);
            foreach (string old in LogRetention.ToDelete(names))
                if (old != name) Delete(Path.Combine(folder, old));
            return Path.Combine(folder, name);
        }

        /// <summary>Empty when the folder cannot be read.</summary>
        static List<string> SessionNames(string folder)
        {
            var names = new List<string>();
            try
            {
                foreach (string path in Directory.GetFiles(folder, SessionPattern)) names.Add(Path.GetFileName(path));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return names;
        }

        static bool Delete(string path)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
