using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The session log on a folder of its own, without an app. The app another scene test may have
    /// left running takes over <see cref="HudLog"/> again when the service here is disposed.
    /// </summary>
    public sealed class LogServiceTests
    {
        const string DetailedPref = "hud.log.detailed";

        readonly struct Probe : IHudEvent
        {
            readonly int number;

            public Probe(int number) { this.number = number; }

            public string Name { get { return "test.probe"; } }

            public void Describe(LogFields into) { into.Num("n", number); }
        }

        string folder;
        HudLogService service;
        bool hadPref;
        int pref;

        [SetUp]
        public void MakeFolder()
        {
            folder = Path.Combine(Application.temporaryCachePath, "log-test-" + Guid.NewGuid().ToString("N"));
            hadPref = PlayerPrefs.HasKey(DetailedPref);
            pref = PlayerPrefs.GetInt(DetailedPref);
        }

        [TearDown]
        public void RemoveFolder()
        {
            if (service != null) service.Dispose();
            service = null;
            if (hadPref) PlayerPrefs.SetInt(DetailedPref, pref);
            else PlayerPrefs.DeleteKey(DetailedPref);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            if (File.Exists(folder)) File.Delete(folder);
        }

        [Test]
        public void Session_StartsWithAHeaderLine()
        {
            Start();
            service.Flush();

            var first = Entries()[0];
            Assert.AreEqual("app.started", first.Event);
            Assert.AreEqual("app", first.Area);
            var keys = new List<string>();
            foreach (var field in first.Fields) keys.Add(field.Key);
            CollectionAssert.AreEqual(new[] { "version", "dev", "device", "os", "model", "layers", "ms" }, keys);
        }

        [Test]
        public void Event_LandsInTheFileAndTheBuffer()
        {
            Start();
            var events = new HudEvents();
            using (events.SubscribeAll(service)) events.Publish(new Probe(7));
            service.Flush();

            Assert.AreEqual("test.probe", service.Recent.FromNewest(0).Event);
            var entries = Entries();
            var last = entries[entries.Count - 1];
            Assert.AreEqual("test.probe", last.Event);
            Assert.AreEqual(7, last.Fields[0].Number);
        }

        [Test]
        public void Pause_FlushesEverythingQueued()
        {
            Start();
            for (int i = 0; i < 200; i++) HudLog.Info("test", "entry " + i);
            // There is no app here; its pause hook calls this same Flush.
            service.Flush();

            Assert.AreEqual(201, Entries().Count);
        }

        [Test]
        public void UnityLogError_IsCaptured()
        {
            Start();
            LogAssert.Expect(LogType.Error, "boom");
            Debug.LogError("boom");

            var entry = service.Recent.FromNewest(0);
            Assert.AreEqual("unity", entry.Area);
            Assert.AreEqual(LogLevel.Error, entry.Level);
            StringAssert.StartsWith("boom", entry.Message);
        }

        [Test]
        public void ConsoleSink_IsNotCapturedTwice()
        {
            Start();
            LogAssert.Expect(LogType.Warning, "[HUD] once");
            HudLog.Warn("test", "once");
            service.Flush();

            Assert.AreEqual(1, Lines().FindAll(line => line.Contains("once")).Count);
        }

        [Test]
        public void UnwritableFolder_KeepsRunning()
        {
            File.WriteAllText(folder, "");
            LogAssert.Expect(LogType.Warning,
                "[HUD] The session log could not be opened; keeping the last 500 entries in memory only.");
            Start();
            HudLog.Info("test", "still here");
            service.Flush();

            Assert.IsTrue(service.FileProblem);
            Assert.AreEqual("still here", service.Recent.FromNewest(0).Message);
            Assert.AreEqual(1, service.Recent.Warnings);
        }

        [Test]
        public void OldSessions_ArePrunedAtStart()
        {
            Directory.CreateDirectory(folder);
            var old = new List<string>();
            for (int i = 12; i > 0; i--)
            {
                string path = Path.Combine(folder, LogRetention.FileName(DateTime.Now.AddHours(-i)));
                File.WriteAllText(path, "");
                old.Add(path);
            }

            Start();

            Assert.AreEqual(LogRetention.KeepSessions, Directory.GetFiles(folder, "session-*.jsonl").Length);
            Assert.IsTrue(File.Exists(service.SessionFile));
            for (int i = 0; i < old.Count; i++) Assert.AreEqual(i >= 3, File.Exists(old[i]), "Old session " + i);
        }

        [Test]
        public void DetailedLimit_StopsDetailedEntriesOnly()
        {
            Start();
            service.Detailed = true;
            service.DetailedLimitBytes = service.SessionBytes + 1;
            HudLog.Event(new Probe(1), detailed: true);     // under the limit, and takes the file past it
            HudLog.Event(new Probe(2), detailed: true);
            HudLog.Event(new Probe(3), detailed: true);
            HudLog.Event(new Probe(4));
            service.Flush();

            var numbers = new List<double>();
            int warnings = 0;
            foreach (var entry in Entries())
            {
                if (entry.Event == "test.probe") numbers.Add(entry.Fields[0].Number);
                if (entry.Level == LogLevel.Warn && entry.Area == "log") warnings++;
            }
            CollectionAssert.AreEqual(new[] { 1.0, 4.0 }, numbers);
            Assert.AreEqual(1, warnings);
        }

        [Test]
        public void Dispose_ClosesTheFile()
        {
            Start();
            HudLog.Info("test", "last words");
            service.Dispose();

            Assert.AreEqual(2, Entries().Count);
            // Refused while anything still has the file open.
            using (new FileStream(service.SessionFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }

        void Start() { service = new HudLogService(null, folder); }

        List<string> Lines()
        {
            var lines = new List<string>();
            using (var stream = new FileStream(service.SessionFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
            }
            return lines;
        }

        /// <summary>Every line of the file, each of which must be a whole entry.</summary>
        List<LogEntry> Entries()
        {
            var entries = new List<LogEntry>();
            foreach (string line in Lines())
            {
                LogEntry entry;
                Assert.IsTrue(LogLine.TryParse(line, out entry), line);
                entries.Add(entry);
            }
            return entries;
        }
    }
}
