using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class OptionListTests
    {
        static readonly string[] Allowed = { "cpu", "gpu", "ram" };

        [Test]
        public void ParseKeepsStoredOrderAndIgnoresCaseAndSpaces()
        {
            CollectionAssert.AreEqual(new[] { "ram", "cpu" }, OptionList.Parse(" RAM , Cpu ", Allowed));
        }

        [Test]
        public void ParseDropsUnknownAndRepeatedIds()
        {
            CollectionAssert.AreEqual(new[] { "gpu" }, OptionList.Parse("gpu,disk,GPU,", Allowed));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" , ")]
        [TestCase("disk,fan")]
        public void ParseFallsBackToAllOfThem(string stored)
        {
            CollectionAssert.AreEqual(Allowed, OptionList.Parse(stored, Allowed));
        }

        [Test]
        public void ToggleSwitchesOffFromTheDefault()
        {
            Assert.AreEqual("cpu,ram", OptionList.Toggle("", "gpu", Allowed));
        }

        [Test]
        public void ToggleWritesIdsInTheAllowedOrder()
        {
            Assert.AreEqual("cpu,ram", OptionList.Toggle("ram", "cpu", Allowed));
        }

        [Test]
        public void ToggleStoresNothingWhenAllAreChosen()
        {
            Assert.AreEqual("", OptionList.Toggle("cpu,gpu", "ram", Allowed));
        }

        [Test]
        public void ToggleKeepsTheLastId()
        {
            Assert.AreEqual("gpu", OptionList.Toggle("gpu", "GPU", Allowed));
        }

        [Test]
        public void ToggleIgnoresAnUnknownId()
        {
            Assert.AreEqual("cpu", OptionList.Toggle("cpu", "disk", Allowed));
        }
    }
}
