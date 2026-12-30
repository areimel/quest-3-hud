using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class RevisionTests
    {
        const string Headset = "hs_0011223344556677";
        const string Pc = "pc_ffeeddccbbaa9988";

        [Test]
        public void TimeComesBeforeDevice()
        {
            Assert.Greater(Revision.Compare(new Revision(1000, Headset), new Revision(999, Pc)), 0);
            Assert.Greater(Revision.Compare(new Revision(5, Pc), new Revision(5, Headset)), 0);
            Assert.AreEqual(0, Revision.Compare(new Revision(5, Pc), new Revision(5, Pc)));
            Assert.Less(Revision.Compare(null, new Revision(0, "")), 0);
        }

        [Test]
        public void NextFollowsThePreviousEvenWithASlowClock()
        {
            Assert.AreEqual(new Revision(100, Headset), Revision.Next(null, 100, Headset));
            Assert.AreEqual(new Revision(501, Headset), Revision.Next(new Revision(500, Pc), 100, Headset));
            Assert.AreEqual(new Revision(501, Headset), Revision.Next(new Revision(500, Pc), 0, Headset));
        }

        [Test]
        public void NextNeverPassesTheLargestTime()
        {
            var last = new Revision(Revision.MaxTime, Pc);
            Assert.AreEqual(Revision.MaxTime, Revision.Next(last, 100, Headset).T);
            Assert.AreEqual(Revision.MaxTime, Revision.Next(new Revision(long.MaxValue, Pc), 100, Headset).T);
            Assert.AreEqual(Revision.MaxTime, Revision.Next(null, long.MaxValue, Headset).T);
        }

        [Test]
        public void UntouchedLosesToAnyRealEdit()
        {
            Revision untouched = Revision.Untouched(Headset);
            Assert.IsTrue(untouched.IsUntouched);
            Assert.Less(Revision.Compare(untouched, new Revision(1, "")), 0);
        }

        [Test]
        public void IsWrittenAsTAndD()
        {
            string json = HudJson.Write(new Revision(5, Pc));
            StringAssert.Contains("\"t\": 5", json);
            StringAssert.Contains("\"d\": \"" + Pc + "\"", json);
            Revision read;
            Assert.IsTrue(HudJson.TryRead(json, out read));
            Assert.AreEqual(new Revision(5, Pc), read);
        }
    }
}
