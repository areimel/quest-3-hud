using System.Globalization;
using System.Threading;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ResourceFormatTests
    {
        private static ResourceReading Reading(string unit, float? value, float? max = null, float? fraction = null)
        {
            return new ResourceReading { Unit = unit, Value = value, Max = max, Fraction = fraction };
        }

        [TestCase("percent", 42f, "42%")]
        [TestCase("percent", 42.5f, "43%")]
        [TestCase("percent", 0f, "0%")]
        [TestCase("celsius", 39.2f, "39\u00B0C")]
        [TestCase("gigabytes", 5.12f, "5.1 GB")]
        [TestCase("gigabytes", 99.94f, "99.9 GB")]
        [TestCase("gigabytes", 99.96f, "100 GB")]
        [TestCase("gigabytes", 128.4f, "128 GB")]
        [TestCase("bytesPerSecond", 0f, "0 kB/s")]
        [TestCase("bytesPerSecond", 340000f, "340 kB/s")]
        [TestCase("bytesPerSecond", 999400f, "999 kB/s")]
        [TestCase("bytesPerSecond", 999600f, "1.0 MB/s")]
        [TestCase("bytesPerSecond", 2100000f, "2.1 MB/s")]
        [TestCase("bytesPerSecond", 250000000f, "250 MB/s")]
        public void Value_HasAUnit(string unit, float value, string expected)
        {
            Assert.That(ResourceFormat.Value(Reading(unit, value)), Is.EqualTo(expected));
        }

        [TestCase("percent")]
        [TestCase("celsius")]
        [TestCase("gigabytes")]
        [TestCase("bytesPerSecond")]
        public void Unknown_IsDashes(string unit)
        {
            Assert.That(ResourceFormat.Value(Reading(unit, null)), Is.EqualTo("--"));
            Assert.That(ResourceFormat.Detail(Reading(unit, null)), Is.EqualTo(""));
        }

        [Test]
        public void MemoryAndStorage_ShowPercent_WithAmountsAsDetail()
        {
            var reading = Reading("gigabytes", 5.1f, 7.6f, 0.671f);

            Assert.That(ResourceFormat.Value(reading), Is.EqualTo("67%"));
            Assert.That(ResourceFormat.Detail(reading), Is.EqualTo("5.1 / 7.6 GB"));
            Assert.That(ResourceFormat.Detail(Reading("gigabytes", 64f, 128f, 0.5f)), Is.EqualTo("64.0 / 128 GB"));
        }

        [Test]
        public void OtherReadings_HaveNoDetail()
        {
            Assert.That(ResourceFormat.Detail(Reading("percent", 42f, 100f, 0.42f)), Is.EqualTo(""));
        }

        [Test]
        public void Text_IgnoresTheDeviceLanguage()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                Assert.That(ResourceFormat.Value(Reading("bytesPerSecond", 2100000f)), Is.EqualTo("2.1 MB/s"));
                Assert.That(ResourceFormat.Detail(Reading("gigabytes", 5.1f, 7.6f)), Is.EqualTo("5.1 / 7.6 GB"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }
    }
}
