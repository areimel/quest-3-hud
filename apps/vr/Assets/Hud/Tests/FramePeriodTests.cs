using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class FramePeriodTests
    {
        private const float Target = 1000f / 72f;

        [Test]
        public void Empty_IsAllZero()
        {
            var period = new FramePeriod(Target);
            Assert.AreEqual(0f, period.MeanMs);
            Assert.AreEqual(0f, period.WorstMs);
            Assert.AreEqual(0, period.LongFrames);
        }

        [Test]
        public void Add_KeepsTheMeanTheWorstAndTheLongCount()
        {
            var period = new FramePeriod(Target);
            period.Add(10f);
            period.Add(14f);
            period.Add(60f);    // a hitch early in the period still shows at its end
            period.Add(12f);

            Assert.AreEqual(24f, period.MeanMs, 0.001f);
            Assert.AreEqual(60f, period.WorstMs);
            Assert.AreEqual(1, period.LongFrames);
        }

        [Test]
        public void Reset_StartsANewPeriod()
        {
            var period = new FramePeriod(Target);
            period.Add(60f);
            period.Reset();
            period.Add(10f);

            Assert.AreEqual(10f, period.MeanMs, 0.001f);
            Assert.AreEqual(10f, period.WorstMs);
            Assert.AreEqual(0, period.LongFrames);
        }

        [Test]
        public void AFrameAtExactlyTheLimit_IsNotLong()
        {
            var period = new FramePeriod(10f);
            period.Add(10f * DetectorSpeed.LongFrameFactor);
            Assert.AreEqual(0, period.LongFrames);
        }
    }
}
