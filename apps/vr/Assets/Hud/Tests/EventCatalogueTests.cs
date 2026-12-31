using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class EventCatalogueTests
    {
        /// <summary>
        /// Every string an event holds, by type. A string is something that can reach the log, so
        /// adding one has to be a deliberate change here too.
        /// </summary>
        private static readonly Dictionary<Type, string[]> StringFields = new Dictionary<Type, string[]>
        {
            { typeof(AppStarted), new[] { "Version", "Device", "Os", "Model" } },
            { typeof(AppRebuilt), new[] { "Profile", "Theme" } },
            { typeof(ProfileChanged), new[] { "Profile" } },
            { typeof(SaveFailed), new[] { "What" } },
            { typeof(ButtonPressed), new[] { "Button" } },
            { typeof(WidgetFailed), new[] { "Widget" } },
            { typeof(ModeChanged), new[] { "From", "To" } },
            { typeof(ModeSuspended), new[] { "Mode" } },
            { typeof(ModeFailed), new[] { "Mode", "Error" } },
            { typeof(ScanLockChanged), new[] { "Label" } },
            { typeof(ScanPhaseChanged), new[] { "From", "To" } },
            { typeof(ScanCompleted), new[] { "Label" } },
            { typeof(DetectorResult), new[] { "L0", "L1" } },
            { typeof(DetectorProblem), new[] { "Problem" } },
            { typeof(CameraChanged), new[] { "State" } },
            { typeof(LinkChanged), new[] { "Peer" } },
            { typeof(LinkSynced), new[] { "Peer" } },
            { typeof(LinkPaired), new[] { "Peer" } },
            { typeof(PhoneFeedChanged), new[] { "Group" } },
            { typeof(MenuOpened), new[] { "Hand", "Menu" } },
            { typeof(MenuPicked), new[] { "Hand", "Menu", "Id" } },
        };

        /// <summary>How many Name fields of an event are written from an enum rather than a string.</summary>
        private static readonly Dictionary<Type, int> EnumNames = new Dictionary<Type, int>
        {
            { typeof(ScanLockChanged), 2 },
        };

        private sealed class ListSink : ILogSink
        {
            public readonly List<LogEntry> Entries = new List<LogEntry>();
            public void Write(LogEntry entry) => Entries.Add(entry);
        }

        [TearDown]
        public void TearDown() => HudLog.Use(null, null);

        [Test]
        public void EveryEvent_DescribesWithAllowedFieldsOnly()
        {
            Type[] types = typeof(HudEvents).Assembly.GetTypes()
                .Where(t => t.IsValueType && !t.IsAbstract && typeof(IHudEvent).IsAssignableFrom(t))
                .ToArray();
            Assert.GreaterOrEqual(types.Length, 25);

            var names = new HashSet<string>();
            foreach (Type type in types)
            {
                var empty = (IHudEvent)Activator.CreateInstance(type);
                StringAssert.IsMatch(@"^[a-z]+\.[a-z-]+$", empty.Name, type.Name);
                Assert.IsTrue(names.Add(empty.Name), "Name used twice: " + empty.Name);
                Describe(empty);

                FieldInfo[] strings = type.GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .Where(f => f.FieldType == typeof(string))
                    .ToArray();
                string[] expected = StringFields.TryGetValue(type, out string[] listed) ? listed : Array.Empty<string>();
                CollectionAssert.AreEquivalent(expected, strings.Select(f => f.Name), type.Name);

                // Filled in, so that nothing is left out for being absent.
                object filled = Activator.CreateInstance(type);
                foreach (FieldInfo field in strings) field.SetValue(filled, "v-" + field.Name);
                LogFields fields = Describe((IHudEvent)filled);

                string[] texts = Enumerable.Range(0, fields.Count)
                    .Select(i => fields[i])
                    .Where(f => f.Kind == LogFieldKind.Id || f.Kind == LogFieldKind.Name)
                    .Select(f => f.Text)
                    .ToArray();
                EnumNames.TryGetValue(type, out int enums);
                Assert.AreEqual(strings.Length, texts.Length - enums, type.Name);
                foreach (FieldInfo field in strings) CollectionAssert.Contains(texts, "v-" + field.Name, type.Name);
            }
        }

        [Test]
        public void ScanLockChanged_RoundTripsThroughALogLine()
        {
            var step = new LockStep
            {
                Change = LockChange.Switched,
                Reason = LockReason.OverlapTooLow,
                BestIou = 0.25f,
                Boxes = 3,
                SameClassBoxes = 2,
                HeldMs = 1500
            };
            var sink = new ListSink();
            HudLog.Use(sink, () => 42);

            var e = new ScanLockChanged(step, 7, "cup", 0.75f);
            HudLog.Event(in e);

            Assert.AreEqual(1, sink.Entries.Count);
            Assert.IsTrue(LogLine.TryParse(LogLine.Format(sink.Entries[0]), out LogEntry read));
            Assert.AreEqual("scan.lock", read.Event);
            Assert.AreEqual("scan", read.Area);

            Dictionary<string, LogField> fields = read.Fields.ToDictionary(f => f.Key);
            Assert.AreEqual("switched", fields["change"].Text);
            Assert.AreEqual("overlaptoolow", fields["reason"].Text);
            Assert.AreEqual(7, fields["lockId"].Number);
            Assert.AreEqual("cup", fields["label"].Text);
            Assert.AreEqual(1500, fields["heldMs"].Number);
        }

        [Test]
        public void DetectorResult_SkipsAnAbsentSecondBox()
        {
            var e = new DetectorResult(1, 1, 12.5f, "cup", 0.75f, 0.5f, 0.25f, null, 0f, 0f, 0f);

            LogFields fields = Describe(e);

            CollectionAssert.AreEqual(
                new[] { "id", "boxes", "passMs", "l0", "c0", "x0", "y0" },
                Enumerable.Range(0, fields.Count).Select(i => fields[i].Key));
        }

        /// <summary>The event's fields, checked to fit and to have a key each.</summary>
        private static LogFields Describe(IHudEvent e)
        {
            var fields = new LogFields();
            e.Describe(fields);
            Assert.LessOrEqual(fields.Count, LogFields.MaxFields, e.Name);
            Assert.AreEqual(0, fields.Dropped, e.Name + " describes more fields than fit");
            CollectionAssert.AllItemsAreUnique(
                Enumerable.Range(0, fields.Count).Select(i => fields[i].Key).ToArray(), e.Name);
            return fields;
        }
    }
}
