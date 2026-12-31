using System;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class HudEventsTests
    {
        private readonly struct Ping : IHudEvent
        {
            public readonly int Value;
            public Ping(int value) { Value = value; }
            public string Name => "ping";
            public void Describe(LogFields into) => into.Num("value", Value);
        }

        private readonly struct Pong : IHudEvent
        {
            public string Name => "pong";
            public void Describe(LogFields into) { }
        }

        private sealed class Sink : IHudEventSink
        {
            public readonly List<string> Seen = new List<string>();
            public void On<T>(in T e) where T : struct, IHudEvent => Seen.Add(e.Name);
        }

        [Test]
        public void Subscribe_ReceivesOnlyItsType()
        {
            var events = new HudEvents();
            var seen = new List<int>();
            events.Subscribe<Ping>(e => seen.Add(e.Value));

            events.Publish(new Ping(3));
            events.Publish(new Pong());

            CollectionAssert.AreEqual(new[] { 3 }, seen);
        }

        [Test]
        public void Dispose_StopsDelivery()
        {
            var events = new HudEvents();
            int calls = 0;
            IDisposable subscription = events.Subscribe<Ping>(_ => calls++);

            events.Publish(new Ping(1));
            subscription.Dispose();
            subscription.Dispose();
            events.Publish(new Ping(2));

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void DisposeDuringPublish_IsSafe()
        {
            var events = new HudEvents();
            IDisposable first = null;
            IDisposable second = null;
            int firstCalls = 0;
            int secondCalls = 0;
            int lastCalls = 0;
            first = events.Subscribe<Ping>(_ =>
            {
                firstCalls++;
                first.Dispose();
                second.Dispose();
            });
            second = events.Subscribe<Ping>(_ => secondCalls++);
            events.Subscribe<Ping>(_ => lastCalls++);

            Assert.DoesNotThrow(() => events.Publish(new Ping(1)));
            events.Publish(new Ping(2));

            Assert.AreEqual(1, firstCalls);
            Assert.AreEqual(0, secondCalls);
            Assert.AreEqual(2, lastCalls);
        }

        [Test]
        public void SubscribeDuringPublish_TakesEffectNextPublish()
        {
            var events = new HudEvents();
            int late = 0;
            bool added = false;
            events.Subscribe<Ping>(_ =>
            {
                if (added) return;
                added = true;
                events.Subscribe<Ping>(__ => late++);
            });

            events.Publish(new Ping(1));
            Assert.AreEqual(0, late);

            events.Publish(new Ping(2));
            Assert.AreEqual(1, late);
        }

        [Test]
        public void ThrowingHandler_DoesNotStopTheOthers()
        {
            var events = new HudEvents();
            var faults = new List<string>();
            events.Fault = (name, _) => faults.Add(name);
            int calls = 0;
            events.Subscribe<Ping>(_ => throw new InvalidOperationException("boom"));
            events.Subscribe<Ping>(_ => calls++);

            for (int i = 0; i < 3; i++) events.Publish(new Ping(i));

            Assert.AreEqual(3, calls);
            CollectionAssert.AreEqual(new[] { "ping" }, faults);
        }

        [Test]
        public void SubscribeAll_SeesEveryType()
        {
            var events = new HudEvents();
            var sink = new Sink();
            IDisposable subscription = events.SubscribeAll(sink);

            events.Publish(new Ping(1));
            events.Publish(new Pong());
            subscription.Dispose();
            events.Publish(new Ping(2));

            CollectionAssert.AreEqual(new[] { "ping", "pong" }, sink.Seen);
        }

        [Test]
        public void Publish_WithNoSubscribers_DoesNothing()
        {
            var events = new HudEvents();
            Assert.DoesNotThrow(() => events.Publish(new Ping(1)));
        }

        [Test]
        public void LogFields_CapAndFlatten()
        {
            string text = "a\nb" + new string('x', 197);
            var fields = new LogFields().Id("id", text).Name("name", text).Id("none", null);

            Assert.AreEqual(LogFields.MaxId, fields[0].Text.Length);
            Assert.AreEqual(LogFields.MaxName, fields[1].Text.Length);
            StringAssert.StartsWith("a b", fields[0].Text);
            StringAssert.StartsWith("a b", fields[1].Text);
            StringAssert.DoesNotContain("\n", fields[0].Text);
            StringAssert.DoesNotContain("\n", fields[1].Text);
            Assert.AreEqual("", fields[2].Text);
        }

        [Test]
        public void LogFields_IgnoresFieldsPastTheMax()
        {
            var fields = new LogFields();
            for (int i = 0; i < LogFields.MaxFields + 3; i++) fields.Num("k" + i, i);

            Assert.AreEqual(LogFields.MaxFields, fields.Count);
            Assert.AreEqual("k11", fields[fields.Count - 1].Key);

            fields.Clear();
            Assert.AreEqual(0, fields.Count);
        }

        [Test]
        public void LogFields_NanBecomesZero()
        {
            var fields = new LogFields()
                .Num("nan", double.NaN)
                .Num("up", double.PositiveInfinity)
                .Num("down", double.NegativeInfinity)
                .Flag("on", true);

            Assert.AreEqual(0, fields[0].Number);
            Assert.AreEqual(0, fields[1].Number);
            Assert.AreEqual(0, fields[2].Number);
            Assert.AreEqual(1, fields[3].Number);
            Assert.AreEqual(LogFieldKind.Flag, fields[3].Kind);
        }
    }
}
