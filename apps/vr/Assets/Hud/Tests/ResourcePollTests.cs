using System;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class ResourcePollTests
    {
        const long Start = 1000000;
        readonly List<string> log = new List<string>();
        int reads, clears;
        Func<bool> answer;

        [SetUp]
        public void SetUp()
        {
            log.Clear();
            reads = clears = 0;
            answer = () => true;
        }

        ResourcePoll Poll(long everyMs)
        {
            return new ResourcePoll("thing", everyMs, () => { reads++; return answer(); }, () => clears++, log.Add);
        }

        [Test]
        public void ReadsNoMoreOftenThanItsPeriod()
        {
            var poll = Poll(5000);
            poll.Run(Start);
            poll.Run(Start + 4999);
            Assert.AreEqual(1, reads);
            poll.Run(Start + 5000);
            Assert.AreEqual(2, reads);
        }

        [Test]
        public void AClockSetBackReadsAtOnce()
        {
            var poll = Poll(5000);
            poll.Run(Start);
            poll.Run(Start - 1);
            Assert.AreEqual(2, reads);
        }

        [Test]
        public void AFailureClearsTheValueAndWaitsAMinute()
        {
            answer = () => throw new InvalidOperationException("no such call");
            var poll = Poll(0);
            poll.Run(Start);
            poll.Run(Start + 59999);
            Assert.AreEqual(1, reads);
            Assert.AreEqual(1, clears);
            StringAssert.Contains("thing: no such call", log[0]);

            answer = () => true;
            poll.Run(Start + 60000);
            poll.Run(Start + 60001);
            Assert.AreEqual(3, reads, "Back to its own period after a success.");
        }

        [Test]
        public void EmptyAnswersWarnOnceAndOnlyWhenTheyLast()
        {
            answer = () => false;
            var poll = Poll(0);
            for (int i = 0; i < 9; i++) poll.Run(Start + i);
            Assert.IsEmpty(log);
            for (int i = 9; i < 40; i++) poll.Run(Start + i);
            Assert.AreEqual(1, log.Count);
        }
    }
}
