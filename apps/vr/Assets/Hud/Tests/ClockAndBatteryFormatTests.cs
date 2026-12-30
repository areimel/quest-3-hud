using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ClockAndBatteryFormatTests
    {
        private static DateTime At(int hour, int minute, int second = 0)
        {
            return new DateTime(2026, 12, 29, hour, minute, second);
        }

        [TestCase(14, 7, "14:07", "2:07", "PM")]
        [TestCase(0, 0, "00:00", "12:00", "AM")]
        [TestCase(12, 0, "12:00", "12:00", "PM")]
        [TestCase(11, 59, "11:59", "11:59", "AM")]
        [TestCase(23, 59, "23:59", "11:59", "PM")]
        public void Time_And_AmPm(int hour, int minute, string h24, string h12, string amPm)
        {
            Assert.That(ClockFormat.Time(At(hour, minute), true), Is.EqualTo(h24));
            Assert.That(ClockFormat.Time(At(hour, minute), false), Is.EqualTo(h12));
            Assert.That(ClockFormat.AmPm(At(hour, minute)), Is.EqualTo(amPm));
        }

        [Test]
        public void Seconds_ArePadded()
        {
            Assert.That(ClockFormat.Seconds(At(1, 2, 5)), Is.EqualTo("05"));
        }

        [Test]
        public void WeekdayAndDate_AreUpperCaseEnglish()
        {
            Assert.That(ClockFormat.Weekday(At(9, 0)), Is.EqualTo("TUE"));
            Assert.That(ClockFormat.Date(At(9, 0)), Is.EqualTo("29 DEC"));
            Assert.That(ClockFormat.Date(new DateTime(2027, 1, 5)), Is.EqualTo("5 JAN"));
        }

        [TestCase(0, "0:00")]
        [TestCase(59, "0:00")]
        [TestCase(42 * 60, "0:42")]
        [TestCase(3600 + 5 * 60 + 59, "1:05")]
        [TestCase(26 * 3600, "26:00")]
        [TestCase(-600, "0:00")]
        public void Duration_IsHoursAndMinutes(int seconds, string expected)
        {
            Assert.That(ClockFormat.Duration(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));
        }

        [TestCase(-1f, false)]
        [TestCase(float.NaN, false)]
        [TestCase(0f, true)]
        [TestCase(1f, true)]
        public void IsKnown_RejectsUnknown(float level, bool expected)
        {
            Assert.That(BatteryFormat.IsKnown(level), Is.EqualTo(expected));
        }

        [TestCase(0.82f, "82%")]
        [TestCase(0f, "0%")]
        [TestCase(1f, "100%")]
        [TestCase(1.4f, "100%")]
        [TestCase(-1f, "--")]
        public void Percent_FormatsAndClamps(float level, string expected)
        {
            Assert.That(BatteryFormat.Percent(level), Is.EqualTo(expected));
        }

        [TestCase(0.2f, false, true)]
        [TestCase(0.05f, false, true)]
        [TestCase(0.21f, false, false)]
        [TestCase(0.05f, true, false)]
        [TestCase(-1f, false, false)]
        public void IsLow_NeedsKnownUnpluggedAndAtThreshold(float level, bool charging, bool expected)
        {
            Assert.That(BatteryFormat.IsLow(level, charging), Is.EqualTo(expected));
        }

        [TestCase(-1f, 5, 0)]
        [TestCase(0f, 5, 0)]
        [TestCase(0.01f, 5, 1)]
        [TestCase(0.2f, 5, 1)]
        [TestCase(0.21f, 5, 2)]
        [TestCase(0.7f, 10, 7)]
        [TestCase(1f, 5, 5)]
        [TestCase(2f, 5, 5)]
        [TestCase(0.5f, 0, 0)]
        public void Segments_RoundsUp(float level, int count, int expected)
        {
            Assert.That(BatteryFormat.Segments(level, count), Is.EqualTo(expected));
        }
    }
}
