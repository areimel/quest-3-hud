using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class DetectorSpeedTests
    {
        private const float Tolerance = 0.01f;
        private const float TargetFrameMs = 13.89f;

        private static DetectorSpeed Speed()
        {
            return new DetectorSpeed(TargetFrameMs);
        }

        [Test]
        public void ResultsPerSecond_CountsTheLastFiveSeconds()
        {
            var speed = Speed();
            for (var ms = 0; ms < 5000; ms += 250) speed.Result(ms);

            Assert.That(speed.ResultsPerSecond(5000), Is.EqualTo(4f).Within(Tolerance));
            Assert.That(speed.ResultsPerSecond(10000), Is.Zero);
        }

        [Test]
        public void ResultAge_IsMinusOneBeforeAResult()
        {
            var speed = Speed();
            Assert.That(speed.ResultAgeMs(1180), Is.EqualTo(-1L));

            speed.Result(1000);
            Assert.That(speed.ResultAgeMs(1180), Is.EqualTo(180L));
        }

        [Test]
        public void LongFrames_CountsLongFramesOnly()
        {
            var speed = Speed();
            speed.Frame(0, 13.9f);
            speed.Frame(14, 13.9f);
            speed.Frame(42, 27.8f);
            Assert.That(speed.LongFrames, Is.EqualTo(1));

            speed.Frame(62, 20f);
            Assert.That(speed.LongFrames, Is.EqualTo(1));
        }

        [Test]
        public void FrameMs_IsTheOneSecondMean()
        {
            var speed = Speed();
            Assert.That(speed.FrameMs(0), Is.Zero);

            speed.Frame(0, 50f);
            speed.Frame(500, 10f);
            speed.Frame(1500, 20f);

            Assert.That(speed.FrameMs(1500), Is.EqualTo(15f).Within(Tolerance));
        }

        [Test]
        public void WorstFrameMs_IsTheOneSecondMax()
        {
            var speed = Speed();
            Assert.That(speed.WorstFrameMs(0), Is.Zero);

            speed.Frame(0, 50f);
            speed.Frame(500, 20f);
            speed.Frame(1500, 10f);

            Assert.That(speed.WorstFrameMs(1500), Is.EqualTo(20f).Within(Tolerance));
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            var speed = Speed();
            speed.Frame(1000, 30f);
            speed.Result(1000);

            speed.Reset();

            Assert.That(speed.ResultsPerSecond(1000), Is.Zero);
            Assert.That(speed.ResultAgeMs(1000), Is.EqualTo(-1L));
            Assert.That(speed.FrameMs(1000), Is.Zero);
            Assert.That(speed.WorstFrameMs(1000), Is.Zero);
            Assert.That(speed.LongFrames, Is.Zero);
        }

        [Test]
        public void Line_HasTheFigures()
        {
            var speed = Speed();
            var budget = new DetectorBudget(12, 2.0);
            Assert.That(speed.Line(1000, budget),
                Is.EqualTo("0.0/s  age -  0.0 ms  worst 0.0  long 0  12L/2ms"));

            speed.Result(1000);
            speed.Frame(1100, 13.9f);
            speed.Result(1200);
            speed.Frame(1200, 16.1f);

            Assert.That(speed.Line(1380, budget),
                Is.EqualTo("0.4/s  age 180 ms  15.0 ms  worst 16.1  long 0  12L/2ms"));
        }
    }
}
