using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class LogCoreTests
    {
        private const long T0 = 1_000_000;

        private sealed class Sink : ILogSink
        {
            public readonly List<LogEntry> Entries = new List<LogEntry>();

            public void Write(LogEntry entry) => Entries.Add(entry);
        }

        private readonly struct Locked : IHudEvent
        {
            private readonly int[] _described;

            public Locked(int[] described) => _described = described;

            public string Name => "scan.locked";

            public void Describe(LogFields into)
            {
                if (_described != null) _described[0]++;
                into.Num("confidence", 0.875).Flag("first", true).Id("target", "t-7").Name("label", "cup");
            }
        }

        private sealed class DeepException : Exception
        {
            public DeepException() : base("boom")
            {
            }

            public override string StackTrace =>
                string.Join("\r\n", Enumerable.Range(1, 12).Select(i => "at frame" + i));
        }

        [TearDown]
        public void TearDown()
        {
            HudLog.Use(null, null);
            HudLog.Detailed = false;
        }

        private static Sink Listen()
        {
            var sink = new Sink();
            HudLog.Use(sink, () => T0);
            return sink;
        }

        private static LogEntry Entry(string message = "hello", LogLevel level = LogLevel.Info) =>
            new LogEntry { Ms = T0, Level = level, Area = "app", Message = message };

        private static LogEntry Parse(string line)
        {
            Assert.IsTrue(LogLine.TryParse(line, out var entry), line);
            return entry;
        }

        private static int Bytes(string line) => Encoding.UTF8.GetByteCount(line);

        private static string Session(int day) => LogRetention.FileName(new DateTime(2026, 12, day, 14, 28, 5));

        [Test]
        public void Format_RoundTrips()
        {
            foreach (var level in new[] { LogLevel.Info, LogLevel.Warn, LogLevel.Error })
            {
                var read = Parse(LogLine.Format(Entry("hello", level)));

                Assert.AreEqual(T0, read.Ms);
                Assert.AreEqual(level, read.Level);
                Assert.AreEqual("app", read.Area);
                Assert.IsNull(read.Event);
                Assert.AreEqual("hello", read.Message);
                Assert.AreEqual(0, read.Fields.Length);
                Assert.IsFalse(read.Detailed);
            }

            var sink = Listen();
            HudLog.Detailed = true;
            HudLog.Event(new Locked(null), true);
            var written = sink.Entries[0];

            var parsed = Parse(LogLine.Format(written));

            Assert.AreEqual("scan.locked", parsed.Event);
            Assert.IsNull(parsed.Message);
            Assert.IsTrue(parsed.Detailed);
            Assert.AreEqual(4, parsed.Fields.Length);
            CollectionAssert.AreEqual(written.Fields.Select(f => f.Key), parsed.Fields.Select(f => f.Key));
            Assert.AreEqual(LogFieldKind.Num, parsed.Fields[0].Kind);
            Assert.AreEqual(0.875, parsed.Fields[0].Number);
            Assert.AreEqual(LogFieldKind.Flag, parsed.Fields[1].Kind);
            Assert.AreEqual(1.0, parsed.Fields[1].Number);
            // A line does not tell an Id from a Name: both come back as Name.
            Assert.AreEqual(LogFieldKind.Name, parsed.Fields[2].Kind);
            Assert.AreEqual("t-7", parsed.Fields[2].Text);
            Assert.AreEqual(LogFieldKind.Name, parsed.Fields[3].Kind);
            Assert.AreEqual("cup", parsed.Fields[3].Text);
        }

        [Test]
        public void Format_EscapesQuotesBackslashesAndNewlines()
        {
            const string message = "say \"hi\" to C:\\temp\r\nthen\ttab \u0001 \u2028 😀";

            var line = LogLine.Format(Entry(message));

            Assert.IsFalse(line.Any(c => char.IsControl(c) || c == '\u2028'), line);
            StringAssert.Contains("say \\\"hi\\\" to C:\\\\temp\\r\\n", line);
            Assert.AreEqual(message, Parse(line).Message);
        }

        [Test]
        public void Format_CutsToMaxBytes_AndStaysValidJson()
        {
            var longMessage = LogLine.Format(Entry(new string('é', 5000)));

            Assert.LessOrEqual(Bytes(longMessage), LogLine.MaxBytes);
            Assert.Greater(Bytes(longMessage), LogLine.MaxBytes - 2);
            StringAssert.StartsWith("ééé", Parse(longMessage).Message);

            var entry = Entry(new string('x', 3000));
            entry.Fields = Enumerable.Range(0, 12)
                .Select(i => new LogField("k" + i, LogFieldKind.Name, 0, new string('"', 200)))
                .ToArray();

            var line = LogLine.Format(entry);
            var read = Parse(line);

            Assert.LessOrEqual(Bytes(line), LogLine.MaxBytes);
            Assert.IsNull(read.Message);
            Assert.Greater(read.Fields.Length, 0);
            Assert.Less(read.Fields.Length, 12);
            Assert.AreEqual("k0", read.Fields[0].Key);
        }

        [Test]
        public void Parse_SkipsATruncatedLastLine()
        {
            var entry = Entry("a \"quoted\" \u0001 message");
            entry.Event = "scan.locked";
            entry.Fields = new[]
            {
                new LogField("n", LogFieldKind.Num, -1.5, null),
                new LogField("on", LogFieldKind.Flag, 1, null),
                new LogField("id", LogFieldKind.Id, 0, "a}b,c")
            };
            entry.Detailed = true;
            var line = LogLine.Format(entry);

            for (var length = 0; length < line.Length; length++)
            {
                Assert.IsFalse(LogLine.TryParse(line.Substring(0, length), out var cut), line.Substring(0, length));
                Assert.IsNull(cut);
            }

            Assert.IsFalse(LogLine.TryParse(null, out _));
            Assert.IsFalse(LogLine.TryParse("not json", out _));
            Assert.IsFalse(LogLine.TryParse(line + "}", out _));
            Assert.IsTrue(LogLine.TryParse(line, out _));
        }

        [Test]
        public void Buffer_KeepsTheNewest500()
        {
            var buffer = new LogBuffer();
            for (var i = 0; i < LogBuffer.Capacity + 20; i++)
            {
                buffer.Write(Entry(i.ToString()));
            }

            Assert.AreEqual(LogBuffer.Capacity, buffer.Count);
            Assert.AreEqual("519", buffer.FromNewest(0).Message);
            Assert.AreEqual("20", buffer.FromNewest(LogBuffer.Capacity - 1).Message);
        }

        [Test]
        public void Buffer_CountsWarningsAndErrors()
        {
            var buffer = new LogBuffer();
            buffer.Write(Entry("w", LogLevel.Warn));
            buffer.Write(Entry("e", LogLevel.Error));
            for (var i = 0; i < LogBuffer.Capacity; i++)
            {
                buffer.Write(Entry());
            }

            buffer.Write(Entry("w", LogLevel.Warn));

            Assert.AreEqual(2, buffer.Warnings);
            Assert.AreEqual(1, buffer.Errors);
        }

        [Test]
        public void Buffer_VersionBumpsPerWrite()
        {
            var buffer = new LogBuffer();
            var before = buffer.Version;

            buffer.Write(Entry());
            buffer.Write(Entry());

            Assert.AreEqual(before + 2, buffer.Version);
        }

        [Test]
        public void Retention_DeletesAllButTheNewestTen()
        {
            var names = Enumerable.Range(1, 13).Reverse().Select(Session).ToList();

            var doomed = LogRetention.ToDelete(names);

            CollectionAssert.AreEqual(new[] { Session(1), Session(2), Session(3) }, doomed);
            Assert.AreEqual(0, LogRetention.ToDelete(names.Take(LogRetention.KeepSessions).ToList()).Count);
        }

        [Test]
        public void Retention_IgnoresOtherFiles()
        {
            var names = Enumerable.Range(1, 10).Select(Session).ToList();
            names.Add("notes.txt");
            names.Add("session-old.jsonl");
            names.Add("session-20200101-000000.jsonl.bak");
            names.Add("session-2020010a-000000.jsonl");

            Assert.AreEqual(0, LogRetention.ToDelete(names).Count);
        }

        [Test]
        public void FileName_IsSortableByTime()
        {
            var earlier = LogRetention.FileName(new DateTime(2026, 9, 30, 23, 59, 59));
            var later = LogRetention.FileName(new DateTime(2026, 12, 31, 14, 28, 5));

            Assert.AreEqual("session-20261231-142805.jsonl", later);
            Assert.Less(string.CompareOrdinal(earlier, later), 0);
        }

        [Test]
        public void HudLog_EventUsesTheNamePrefixAsArea()
        {
            var sink = Listen();

            HudLog.Event(new Locked(null));

            var entry = sink.Entries.Single();
            Assert.AreEqual("scan", entry.Area);
            Assert.AreEqual("scan.locked", entry.Event);
            Assert.AreEqual(LogLevel.Info, entry.Level);
            Assert.AreEqual(T0, entry.Ms);
            Assert.AreEqual(4, entry.Fields.Length);
            Assert.IsFalse(entry.Detailed);
        }

        [Test]
        public void HudLog_DetailedEventIsDroppedWhenDetailedIsOff()
        {
            var sink = Listen();
            var described = new int[1];

            HudLog.Event(new Locked(described), true);

            Assert.AreEqual(0, sink.Entries.Count);
            Assert.AreEqual(0, described[0]);

            HudLog.Detailed = true;
            HudLog.Event(new Locked(described), true);

            Assert.IsTrue(sink.Entries.Single().Detailed);
        }

        [Test]
        public void HudLog_MarkCountsUp()
        {
            var sink = Listen();

            Assert.AreEqual(1, HudLog.Mark());
            Assert.AreEqual(2, HudLog.Mark());

            var entry = sink.Entries[1];
            Assert.AreEqual("mark", entry.Event);
            Assert.AreEqual("mark", entry.Area);
            Assert.AreEqual("n", entry.Fields.Single().Key);
            Assert.AreEqual(2.0, entry.Fields[0].Number);

            Listen();
            Assert.AreEqual(1, HudLog.Mark());
        }

        [Test]
        public void HudLog_WithNoSink_DoesNothing()
        {
            HudLog.Use(null, null);
            var described = new int[1];

            Assert.DoesNotThrow(() =>
            {
                HudLog.Info("app", "a");
                HudLog.Warn("app", "b");
                HudLog.Error("app", "c");
                HudLog.Error("app", new DeepException());
                HudLog.Event(new Locked(described));
                HudLog.Mark();
            });
            Assert.AreEqual(0, described[0]);
        }

        [Test]
        public void HudLog_ExceptionKeepsEightStackLines()
        {
            var sink = Listen();

            HudLog.Error("link", new DeepException());

            var entry = sink.Entries.Single();
            var lines = entry.Message.Split('\n');
            Assert.AreEqual(LogLevel.Error, entry.Level);
            Assert.AreEqual("link", entry.Area);
            Assert.AreEqual(9, lines.Length);
            Assert.AreEqual("DeepException: boom", lines[0]);
            Assert.AreEqual("at frame1", lines[1]);
            Assert.AreEqual("at frame8", lines[8]);
        }
    }
}
