using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ResourceMonitorTests
    {
        private const long Gi = 1024L * 1024L * 1024L;

        private ResourceMonitor _monitor;
        private long _now;

        [SetUp]
        public void SetUp()
        {
            _monitor = new ResourceMonitor();
            _now = 1000000;
        }

        // Ten seconds apart, so that no rate or average reaches across.
        private ResourceReading Next(string id, ResourceSample sample)
        {
            _now += 10000;
            _monitor.Add(sample, _now);
            return _monitor.Latest.Find(id);
        }

        private ResourceReading At(long utcMs, float? cpu)
        {
            _monitor.Add(new ResourceSample { CpuPercent = cpu }, utcMs);
            return _monitor.Latest.Find(ResourceCatalog.Cpu);
        }

        private ResourceReading Cpu(float? percent)
        {
            // Held for five seconds, so that the average is this value.
            _now += 10000;
            return Hold(_now, percent);
        }

        private ResourceReading Hold(long fromMs, float? cpu)
        {
            for (int i = 0; i < 4; i++)
            {
                At(fromMs + i * 1000, cpu);
            }

            return At(fromMs + 4000, cpu);
        }

        private ResourceReading Ram(long? used, long? total)
        {
            return Next(ResourceCatalog.Ram, new ResourceSample { RamUsedBytes = used, RamTotalBytes = total });
        }

        private ResourceReading Temp(float? celsius, int? status = null)
        {
            return Next(ResourceCatalog.Temperature,
                new ResourceSample { BatteryCelsius = celsius, ThermalStatus = status });
        }

        [Test]
        public void Catalog_ListsReadingsInOrder()
        {
            Assert.That(ResourceCatalog.Ids, Is.EqualTo(new[]
                { "cpu", "gpu", "ram", "temperature", "storage", "download", "upload" }));
            Assert.That(ResourceCatalog.All.Count, Is.EqualTo(ResourceCatalog.Ids.Count));
            var labels = new[] { "CPU", "GPU", "RAM", "Temp", "Storage", "Down", "Up" };
            for (int i = 0; i < ResourceCatalog.All.Count; i++)
            {
                Assert.That(ResourceCatalog.All[i].Id, Is.EqualTo(ResourceCatalog.Ids[i]));
                Assert.That(ResourceCatalog.All[i].Label, Is.EqualTo(labels[i]));
            }

            Assert.That(ResourceCatalog.Find("ram").Unit, Is.EqualTo("gigabytes"));
            Assert.That(ResourceCatalog.Find("fan"), Is.Null);
        }

        [Test]
        public void BeforeAnySample_EveryReadingIsUnknown()
        {
            Assert.That(_monitor.Latest.AtUtcMs, Is.EqualTo(0));
            Assert.That(_monitor.Latest.Readings.ConvertAll(r => r.Id), Is.EqualTo(ResourceCatalog.Ids));
            foreach (var reading in _monitor.Latest.Readings)
            {
                Assert.That(reading.Level, Is.EqualTo(ResourceLevel.Unknown));
                Assert.That(reading.Value, Is.Null);
                Assert.That(reading.Fraction, Is.Null);
                Assert.That(reading.History, Is.Empty);
                Assert.That(reading.Label, Is.EqualTo(ResourceCatalog.Find(reading.Id).Label));
            }
        }

        [Test]
        public void EachSample_MakesANewSnapshot_AndLeavesTheOldOne()
        {
            At(1000, 10f);
            var first = _monitor.Latest;
            At(2000, 20f);

            Assert.That(_monitor.Latest, Is.Not.SameAs(first));
            Assert.That(_monitor.Latest.AtUtcMs, Is.EqualTo(2000));
            Assert.That(first.Find("cpu").Value, Is.EqualTo(10f));
            Assert.That(first.Find("cpu").History.Count, Is.EqualTo(1));
        }

        [Test]
        public void CpuAndGpu_ReportPercent()
        {
            _monitor.Add(new ResourceSample { CpuPercent = 42f, GpuPercent = 130f }, 1000);
            var cpu = _monitor.Latest.Find("cpu");
            var gpu = _monitor.Latest.Find("gpu");

            Assert.That(cpu.Value, Is.EqualTo(42f));
            Assert.That(cpu.Max, Is.EqualTo(100f));
            Assert.That(cpu.Fraction, Is.EqualTo(0.42f).Within(0.0001f));
            Assert.That(cpu.Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(gpu.Value, Is.EqualTo(100f));
            Assert.That(gpu.Fraction, Is.EqualTo(1f));
            Assert.That(gpu.Level, Is.EqualTo(ResourceLevel.Normal), "One sample is not an average yet.");
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(null)]
        public void BadLoad_IsUnknown(float? percent)
        {
            var reading = Cpu(percent);

            Assert.That(reading.Level, Is.EqualTo(ResourceLevel.Unknown));
            Assert.That(reading.Value, Is.Null);
            Assert.That(reading.Fraction, Is.Null);
        }

        [Test]
        public void Load_IsHighFrom90_UntilBelow85()
        {
            Assert.That(Cpu(89.9f).Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(Cpu(90f).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Cpu(85f).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Cpu(84.9f).Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(Cpu(89f).Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [Test]
        public void Load_IsJudgedOnTheAverageOfFiveSeconds()
        {
            for (int i = 0; i < 4; i++)
            {
                At(i * 1000, 80f);
            }

            var spike = At(4000, 100f);

            Assert.That(spike.Value, Is.EqualTo(100f));
            Assert.That(spike.Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [Test]
        public void Load_ForgetsSamplesFiveSecondsOld()
        {
            At(1000, 0f);
            for (int second = 2; second < 6; second++)
            {
                Assert.That(At(second * 1000, 90f).Level, Is.EqualTo(ResourceLevel.Normal));
            }

            Assert.That(At(6000, 90f).Level, Is.EqualTo(ResourceLevel.High));
        }

        [Test]
        public void Load_IsNotHighUntilFiveSecondsAreIn_AtTheStartAndAfterSleep()
        {
            foreach (long start in new long[] { 1000, 3600000 })
            {
                for (int i = 0; i < 4; i++)
                {
                    Assert.That(At(start + i * 1000, 100f).Level, Is.EqualTo(ResourceLevel.Normal));
                }

                Assert.That(At(start + 4000, 100f).Level, Is.EqualTo(ResourceLevel.High));
                Hold(start + 5000, 10f);
            }
        }

        [Test]
        public void Load_GoingUnknownForgetsHighAndTheAverage()
        {
            Assert.That(Hold(1000, 100f).Level, Is.EqualTo(ResourceLevel.High));
            At(6000, null);

            Assert.That(At(7000, 87f).Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [Test]
        public void Ram_IsInBinaryGigabytes_AndStorageInDecimal()
        {
            _monitor.Add(new ResourceSample
            {
                RamUsedBytes = 2 * Gi,
                RamTotalBytes = 8 * Gi,
                StorageUsedBytes = 64000000000L,
                StorageTotalBytes = 128000000000L
            }, 1000);
            var ram = _monitor.Latest.Find("ram");
            var storage = _monitor.Latest.Find("storage");

            Assert.That(ram.Value, Is.EqualTo(2f));
            Assert.That(ram.Max, Is.EqualTo(8f));
            Assert.That(ram.Fraction, Is.EqualTo(0.25f));
            Assert.That(storage.Value, Is.EqualTo(64f));
            Assert.That(storage.Max, Is.EqualTo(128f));
            Assert.That(storage.Fraction, Is.EqualTo(0.5f));
        }

        [TestCase("ram")]
        [TestCase("storage")]
        public void Space_IsHighFrom90Percent_UntilBelow85(string id)
        {
            System.Func<long, ResourceLevel> level = used => Next(id, new ResourceSample
            {
                RamUsedBytes = used * Gi,
                RamTotalBytes = 1000 * Gi,
                StorageUsedBytes = used * Gi,
                StorageTotalBytes = 1000 * Gi
            }).Level;

            Assert.That(level(899), Is.EqualTo(ResourceLevel.Normal));
            Assert.That(level(900), Is.EqualTo(ResourceLevel.High));
            Assert.That(level(850), Is.EqualTo(ResourceLevel.High));
            Assert.That(level(849), Is.EqualTo(ResourceLevel.Normal));
            Assert.That(level(899), Is.EqualTo(ResourceLevel.Normal));
        }

        [TestCase(1L, null)]
        [TestCase(1L, 0L)]
        [TestCase(1L, -5L)]
        [TestCase(null, 8L)]
        [TestCase(-1L, 8L)]
        public void Space_WithoutAUsableAmountAndTotal_IsUnknown(long? used, long? total)
        {
            var reading = Ram(used, total);

            Assert.That(reading.Level, Is.EqualTo(ResourceLevel.Unknown));
            Assert.That(reading.Value, Is.Null);
            Assert.That(reading.Fraction, Is.Null);
        }

        [Test]
        public void Space_GoingUnknownForgetsHigh()
        {
            Ram(95, 100);
            Ram(95, null);

            Assert.That(Ram(87, 100).Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [TestCase(10f, 0f)]
        [TestCase(20f, 0f)]
        [TestCase(35f, 0.5f)]
        [TestCase(50f, 1f)]
        [TestCase(60f, 1f)]
        public void Temperature_FillsFrom20To50Degrees(float celsius, float fraction)
        {
            var reading = Temp(celsius);

            Assert.That(reading.Value, Is.EqualTo(celsius));
            Assert.That(reading.Max, Is.Null);
            Assert.That(reading.Fraction, Is.EqualTo(fraction).Within(0.0001f));
        }

        [Test]
        public void Temperature_IsHighFrom45_UntilBelow42()
        {
            Assert.That(Temp(44.9f).Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(Temp(45f).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Temp(42f).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Temp(41.9f).Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(Temp(44f).Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [Test]
        public void Temperature_SevereStatusIsHigh_WhateverTheDegrees()
        {
            Assert.That(Temp(30f, 2).Level, Is.EqualTo(ResourceLevel.Normal));
            Assert.That(Temp(30f, 3).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Temp(30f, 4).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Temp(43f, 2).Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(Temp(30f, 2).Level, Is.EqualTo(ResourceLevel.Normal));
        }

        [Test]
        public void Temperature_SevereWithoutDegrees_IsHighWithNoValue()
        {
            var reading = Temp(null, 3);

            Assert.That(reading.Level, Is.EqualTo(ResourceLevel.High));
            Assert.That(reading.Value, Is.Null);
            Assert.That(reading.Fraction, Is.Null);
            Assert.That(Temp(null, 2).Level, Is.EqualTo(ResourceLevel.Unknown));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(null)]
        public void Temperature_GoingUnknownForgetsHigh(float? bad)
        {
            Temp(46f);
            var unknown = Temp(bad);

            Assert.That(unknown.Level, Is.EqualTo(ResourceLevel.Unknown));
            Assert.That(unknown.Value, Is.Null);
            Assert.That(Temp(43f).Level, Is.EqualTo(ResourceLevel.Normal));
        }
    }
}
