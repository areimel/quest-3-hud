using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class PhoneFormatTests
    {
        private static readonly DateTime Noon = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Local);

        private static PhoneSteps Since(int hour, int minute)
        {
            var local = new DateTime(2026, 6, 15, hour, minute, 0, DateTimeKind.Local);
            return new PhoneSteps { SinceMs = new DateTimeOffset(local).ToUnixTimeMilliseconds() };
        }

        [Test]
        public void Coordinates_HaveFourDecimalsAndCompassLetters()
        {
            var place = new PhoneLocation { Lat = 51.50741, Lon = -0.12776 };

            Assert.AreEqual("51.5074\u00B0 N, 0.1278\u00B0 W", PhoneFormat.Coordinates(place));
            Assert.AreEqual("33.8688\u00B0 S", PhoneFormat.Latitude(-33.8688));
            Assert.AreEqual("0.0000\u00B0 N", PhoneFormat.Latitude(0));
            Assert.AreEqual("0.0000\u00B0 E", PhoneFormat.Longitude(0));
        }

        [Test]
        public void AltitudeLine_LeavesOutWhatIsUnknown()
        {
            var both = new PhoneLocation { AltitudeM = 35.2, AccuracyM = 4.5 };

            Assert.AreEqual("Alt 35 m, \u00B15 m", PhoneFormat.AltitudeLine(both));
            Assert.AreEqual("Alt 35 m", PhoneFormat.AltitudeLine(new PhoneLocation { AltitudeM = 35 }));
            Assert.AreEqual("\u00B11.5 km", PhoneFormat.AltitudeLine(new PhoneLocation { AccuracyM = 1500 }));
            Assert.AreEqual("--", PhoneFormat.AltitudeLine(new PhoneLocation()));
        }

        [TestCase(0, "0.0")]
        [TestCase(1.3, "4.7")]
        [TestCase(2.77, "10")]
        [TestCase(3.4, "12")]
        public void Speed_IsKmhWithADecimalBelowTen(double mps, string expected)
        {
            Assert.AreEqual(expected, PhoneFormat.SpeedKmh(mps));
        }

        [Test]
        public void StepsAndPercent_Format()
        {
            Assert.AreEqual("8,432", PhoneFormat.Steps(8432));
            Assert.AreEqual("87%", PhoneFormat.Percent(87));
        }

        [Test]
        public void StepsLine_SaysTodayFromMidnight()
        {
            Assert.AreEqual("Steps today", PhoneFormat.StepsLine(new PhoneSteps(), Noon, true));
            Assert.AreEqual("Steps today", PhoneFormat.StepsLine(Since(0, 1), Noon, true));
        }

        [Test]
        public void StepsLine_SaysSinceWhenTheCountBeganLater()
        {
            Assert.AreEqual("Steps since 14:05", PhoneFormat.StepsLine(Since(14, 5), Noon, true));
            Assert.AreEqual("Steps since 2:05 PM", PhoneFormat.StepsLine(Since(14, 5), Noon, false));
        }

        [Test]
        public void Signal_NamesTheNetworkAndBars()
        {
            Assert.AreEqual("No signal", PhoneFormat.Signal(
                new PhoneSignal { Network = PhoneNetwork.None, Bars = 0 }));
            Assert.AreEqual("Wi-Fi, 3 of 4 bars", PhoneFormat.Signal(
                new PhoneSignal { Network = PhoneNetwork.Wifi, Bars = 3 }));
            Assert.AreEqual("5G, 2 of 4 bars", PhoneFormat.Signal(
                new PhoneSignal { Network = PhoneNetwork.Cell, Generation = "5g", Bars = 2 }));
            Assert.AreEqual("Cell", PhoneFormat.Signal(new PhoneSignal { Network = PhoneNetwork.Cell }));
        }

        [Test]
        public void UnknownValues_ShowDashes()
        {
            Assert.AreEqual("--", PhoneFormat.Latitude(null));
            Assert.AreEqual("--", PhoneFormat.Longitude(null));
            Assert.AreEqual("--", PhoneFormat.Coordinates(null));
            Assert.AreEqual("--", PhoneFormat.AltitudeLine(null));
            Assert.AreEqual("--", PhoneFormat.SpeedKmh(null));
            Assert.AreEqual("--", PhoneFormat.Steps(null));
            Assert.AreEqual("--", PhoneFormat.StepsLine(null, Noon, true));
            Assert.AreEqual("--", PhoneFormat.Percent(null));
            Assert.AreEqual("--", PhoneFormat.Signal(null));
            Assert.AreEqual("--", PhoneFormat.Signal(new PhoneSignal()));
        }
    }
}
