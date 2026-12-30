using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>Network speed, history and the JSON form of the resource feed.</summary>
    public class ResourceFeedTests
    {
        private ResourceMonitor _monitor;

        [SetUp]
        public void SetUp()
        {
            _monitor = new ResourceMonitor();
        }

        private ResourceReading Down(long utcMs, long? received)
        {
            _monitor.Add(new ResourceSample { ReceivedBytes = received }, utcMs);
            return _monitor.Latest.Find(ResourceCatalog.Download);
        }

        private ResourceReading Cpu(long utcMs, float? percent)
        {
            _monitor.Add(new ResourceSample { CpuPercent = percent }, utcMs);
            return _monitor.Latest.Find(ResourceCatalog.Cpu);
        }

        [Test]
        public void Rate_IsBytesPerSecondBetweenSamples()
        {
            var first = Down(10000, 5000);
            Assert.That(first.Value, Is.Null);
            Assert.That(first.Level, Is.EqualTo(ResourceLevel.Unknown));

            var second = Down(12000, 11000);
            Assert.That(second.Value, Is.EqualTo(3000f));
            Assert.That(second.Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(second.Max, Is.Null);
            Assert.That(second.Fraction, Is.Null);
        }

        [Test]
        public void Rates_UseTheirOwnCounters()
        {
            _monitor.Add(new ResourceSample { ReceivedBytes = 0, SentBytes = 0 }, 10000);
            _monitor.Add(new ResourceSample { ReceivedBytes = 800, SentBytes = 300 }, 11000);

            Assert.That(_monitor.Latest.Find("download").Value, Is.EqualTo(800f));
            Assert.That(_monitor.Latest.Find("upload").Value, Is.EqualTo(300f));
        }

        [Test]
        public void Rate_AfterACounterReset_IsUnknownOnce()
        {
            Down(10000, 5000);

            Assert.That(Down(11000, 100).Value, Is.Null);
            Assert.That(Down(12000, 400).Value, Is.EqualTo(300f));
        }

        [TestCase(10000)]
        [TestCase(9000)]
        public void Rate_WhenNoTimePassed_IsUnknown(int utcMs)
        {
            Down(10000, 100);

            Assert.That(Down(utcMs, 200).Value, Is.Null);
        }

        [Test]
        public void Rate_AcrossAGapOverFiveSeconds_IsUnknown()
        {
            Down(10000, 0);

            Assert.That(Down(15000, 5000).Value, Is.EqualTo(1000f));
            Assert.That(Down(20001, 9000).Value, Is.Null);
            Assert.That(Down(21001, 9500).Value, Is.EqualTo(500f));
        }

        [TestCase(null)]
        [TestCase(-1L)]
        public void Rate_WithoutACount_IsUnknownUntilTwoCountsAgain(long? bad)
        {
            Down(10000, 100);

            Assert.That(Down(11000, bad).Value, Is.Null);
            Assert.That(Down(12000, 300).Value, Is.Null);
            Assert.That(Down(13000, 400).Value, Is.EqualTo(100f));
        }

        [Test]
        public void History_HoldsOnePointASecond_OldestFirst()
        {
            Cpu(10000, 10f);
            Cpu(11000, 20f);
            var reading = Cpu(11900, 30f);

            Assert.That(reading.History, Is.EqualTo(new float?[] { 0.1f, 0.3f }).Within(0.0001f));
        }

        [Test]
        public void History_MarksMissedAndUnknownSecondsAsGaps()
        {
            Cpu(10000, 10f);
            Cpu(13000, 40f);
            var reading = Cpu(14000, null);

            Assert.That(reading.History,
                Is.EqualTo(new float?[] { 0.1f, null, null, 0.4f, null }).Within(0.0001f));
        }

        [Test]
        public void History_KeepsSixtyPoints()
        {
            ResourceReading reading = null;
            for (int i = 0; i < 70; i++)
            {
                reading = Cpu(10000 + i * 1000, i);
            }

            Assert.That(reading.History.Count, Is.EqualTo(60));
            Assert.That(reading.History[0], Is.EqualTo(0.10f).Within(0.0001f));
            Assert.That(reading.History[59], Is.EqualTo(0.69f).Within(0.0001f));
        }

        [Test]
        public void History_AfterALongJump_IsAllGapsButTheLast()
        {
            Cpu(10000, 10f);
            var reading = Cpu(100000000000L, 50f);

            Assert.That(reading.History.Count, Is.EqualTo(60));
            Assert.That(reading.History.Count(point => point.HasValue), Is.EqualTo(1));
            Assert.That(reading.History[59], Is.EqualTo(0.5f));
        }

        [Test]
        public void History_IsClearedWhenTheClockGoesBack()
        {
            for (int second = 10; second < 15; second++)
            {
                Cpu(second * 1000, 100f);
            }

            var reading = Cpu(5000, 87f);

            Assert.That(reading.History, Is.EqualTo(new float?[] { 0.87f }).Within(0.0001f));
            Assert.That(reading.Level, Is.EqualTo(ResourceLevel.High), "high is not a matter of time");
        }

        [Test]
        public void RateHistory_IsSharesOfThePeak_WithAFloor()
        {
            Down(10000, 0);
            var quiet = Down(11000, 50000);
            Assert.That(quiet.History, Is.EqualTo(new float?[] { null, 0.5f }).Within(0.0001f));

            var busy = Down(12000, 450000);
            Assert.That(busy.History, Is.EqualTo(new float?[] { null, 0.125f, 1f }).Within(0.0001f));
            Assert.That(busy.Value, Is.EqualTo(400000f));
        }

        [Test]
        public void RateHistory_RescalesOnceThePeakIsAMinuteOld()
        {
            Down(10000, 0);
            long total = 1000000;
            var reading = Down(11000, total);
            for (int i = 2; i <= 61; i++)
            {
                total += 200000;
                reading = Down(10000 + i * 1000, total);
            }

            Assert.That(reading.History.Count, Is.EqualTo(60));
            Assert.That(reading.History, Is.All.EqualTo(1f));
        }

        [Test]
        public void Json_LeavesOutUnknownValues_AndRoundTrips()
        {
            Cpu(10000, 42f);
            Cpu(12000, 43f);
            string json = HudJson.Write(_monitor.Latest);
            var root = JObject.Parse(json);
            var cpu = (JObject)root["readings"][0];
            var gpu = (JObject)root["readings"][1];

            Assert.That((int)root["version"], Is.EqualTo(1));
            Assert.That((long)root["atUtcMs"], Is.EqualTo(12000));
            Assert.That((string)cpu["id"], Is.EqualTo("cpu"));
            Assert.That((float)cpu["value"], Is.EqualTo(43f));
            Assert.That(cpu.ContainsKey("fraction"), Is.True);
            Assert.That(gpu.ContainsKey("level"), Is.True);
            Assert.That(gpu.ContainsKey("value"), Is.False);
            Assert.That(gpu.ContainsKey("max"), Is.False);
            Assert.That(gpu.ContainsKey("fraction"), Is.False);

            ResourceSnapshot read;
            Assert.That(HudJson.TryRead(json, out read), Is.True);
            Assert.That(read.Version, Is.EqualTo(ResourceSnapshot.CurrentVersion));
            Assert.That(read.AtUtcMs, Is.EqualTo(12000));
            Assert.That(read.Readings.Count, Is.EqualTo(ResourceCatalog.Ids.Count));
            Assert.That(read.Find("cpu").Value, Is.EqualTo(43f));
            Assert.That(read.Find("cpu").Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(read.Find("cpu").History,
                Is.EqualTo(new float?[] { 0.42f, null, 0.43f }).Within(0.0001f));
            Assert.That(read.Find("gpu").Value, Is.Null);
            Assert.That(read.Find("gpu").Level, Is.EqualTo(ResourceLevel.Unknown));
        }
    }
}
