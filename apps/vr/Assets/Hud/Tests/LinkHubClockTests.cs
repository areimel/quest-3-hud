using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Whose clock link time is, and what a moved one sends again.</summary>
    public sealed partial class LinkHubTests
    {
        const long PhoneOffset = -3000;

        long StoredOffset { get { return edits.Index.ClockOffsetMs; } }

        [Test]
        public void WithAPcOnlyItsClockMovesLinkTime()
        {
            GoLive(pc);
            timeMoves = 0;
            Start(phone, PhoneOffset);
            hub.Phone.SetOffset(PhoneOffset - 60000);
            Assert.AreEqual(PcOffset, StoredOffset);
            Assert.AreEqual(PhoneOffset - 60000, hub.Phone.OffsetMs);
            Assert.AreEqual(0, timeMoves);

            hub.Pc.SetOffset(PcOffset + 60000);
            Assert.AreEqual(PcOffset + 60000, StoredOffset);
            Assert.AreEqual(1, timeMoves);
        }

        [Test]
        public void WithoutAPcThePhonesClockMovesLinkTime()
        {
            hub.Authority = PeerKind.Phone;
            Assert.AreEqual(0, StoredOffset, "nothing measured yet");
            Start(phone, PhoneOffset);
            Assert.AreEqual(PhoneOffset, StoredOffset);
            hub.Phone.SetOffset(PhoneOffset - 60000);
            Assert.AreEqual(PhoneOffset - 60000, StoredOffset);
            Start(pc);
            hub.Pc.SetOffset(PcOffset + 60000);
            Assert.AreEqual(PhoneOffset - 60000, StoredOffset);
        }

        [Test]
        public void ANewAuthoritysOffsetIsTakenOnlyIfItIsLinked()
        {
            GoLive(pc);
            Start(phone, PhoneOffset);
            timeMoves = 0;
            hub.Authority = PeerKind.Phone;
            Assert.AreEqual(PhoneOffset, StoredOffset);
            Assert.Greater(timeMoves, 0);

            hub.Pc.Stop();
            timeMoves = 0;
            hub.Authority = PeerKind.Pc;
            Assert.AreEqual(PhoneOffset, StoredOffset, "kept until the PC is measured");
            Assert.AreEqual(1, timeMoves, "whose clock it is has changed");
        }

        [Test]
        public void AMovedClockResendsARunningTimerOnceToBoth()
        {
            GoLiveBoth();
            TimerEngine.Start(content.State.Timer, Utc + now);
            long anchor = content.State.Timer.AnchorUtcMs;
            edits.MarkState();
            Run(500);
            Revision started = edits.Index.Find("timer").Rev;
            pc.Sent.Clear();
            phone.Sent.Clear();

            hub.Phone.SetOffset(PcOffset + 60000);      // not the authority's
            hub.Pc.SetOffset(PcOffset + TimerEdits.AlertJitterMs);
            Run(100);
            Assert.IsEmpty(pc.Sent);
            Assert.IsEmpty(phone.Sent);

            hub.Pc.SetOffset(PcOffset + 60000);
            Run(100);
            var expected = new Revision(started.T + 1, edits.Index.DeviceId);
            foreach (FakeLink link in new[] { pc, phone })
            {
                LinkDocument doc = link.Docs().Single();
                Assert.AreEqual("timer", doc.Id);
                Assert.AreEqual(expected, doc.Rev);
                Assert.AreEqual(anchor + PcOffset + 60000, (long)doc.Body["anchorUtcMs"]);
            }
        }
    }
}
