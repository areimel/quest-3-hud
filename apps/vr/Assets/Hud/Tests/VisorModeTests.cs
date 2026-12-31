using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class VisorModeTests
    {
        private static readonly string[] Ids = { "standard", "scan", "thermal" };

        [Test]
        public void Ids_HaveStableValues()
        {
            Assert.That(VisorModeIds.Standard, Is.EqualTo("standard"));
            Assert.That(VisorModeIds.Scan, Is.EqualTo("scan"));
            Assert.That(VisorModeIds.Highlight, Is.EqualTo("highlight"));
            Assert.That(VisorModeIds.Thermal, Is.EqualTo("thermal"));
            Assert.That(VisorModeIds.NightVision, Is.EqualTo("night-vision"));
        }

        [TestCase("standard", "scan")]
        [TestCase("scan", "thermal")]
        [TestCase("thermal", "standard")]
        public void Next_StepsAndWraps(string current, string expected)
        {
            Assert.That(VisorModeRules.Next(Ids, current), Is.EqualTo(expected));
        }

        [TestCase("night")]
        [TestCase("")]
        [TestCase(null)]
        public void Next_UnknownCurrentGivesFirst(string current)
        {
            Assert.That(VisorModeRules.Next(Ids, current), Is.EqualTo("standard"));
        }

        [Test]
        public void Next_SingleModeStaysPut()
        {
            Assert.That(VisorModeRules.Next(new[] { "standard" }, "standard"), Is.EqualTo("standard"));
        }

        [Test]
        public void Next_EmptyListKeepsCurrent()
        {
            Assert.That(VisorModeRules.Next(new string[0], "scan"), Is.EqualTo("scan"));
        }

        [TestCase(false, false, false)]
        [TestCase(true, false, true)]
        [TestCase(false, true, true)]
        [TestCase(true, true, true)]
        public void Suspended_WhileEditingOrAlerting(bool editing, bool alerting, bool expected)
        {
            Assert.That(VisorModeRules.Suspended(editing, alerting), Is.EqualTo(expected));
        }
    }
}
