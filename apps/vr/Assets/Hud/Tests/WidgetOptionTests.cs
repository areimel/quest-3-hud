using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class WidgetOptionTests
    {
        static readonly WidgetOption Skin = WidgetOption.Choice("skin", "Skin", "Bars", "Bars", "Dials");
        static readonly WidgetOption Show = WidgetOption.Many("show", "Readings",
            new[] { "cpu", "gpu" }, new[] { "CPU", "GPU" });

        [Test]
        public void TheDefaultIsNotStored()
        {
            var placement = new WidgetPlacement();
            Assert.IsTrue(Skin.Choose(placement, "Dials"));
            Assert.AreEqual("Dials", placement.Options["skin"]);
            Assert.IsTrue(Skin.Choose(placement, "Bars"));
            Assert.IsFalse(placement.Options.ContainsKey("skin"));
        }

        [Test]
        public void AMultipleOptionIsSwitchedOnAndOff()
        {
            var placement = new WidgetPlacement();
            Assert.IsTrue(Show.Choose(placement, "cpu"));
            Assert.AreEqual("gpu", placement.Options["show"]);
            Assert.IsTrue(Show.Choose(placement, "cpu"));
            Assert.IsFalse(placement.Options.ContainsKey("show"), "All of them is the default.");
        }

        [Test]
        public void AnUnknownValueChangesNothing()
        {
            var placement = new WidgetPlacement();
            Assert.IsFalse(Skin.Choose(placement, "Hologram"));
            Assert.IsEmpty(placement.Options);
        }

        [Test]
        public void AnUnknownStoredValueReadsAsTheDefault()
        {
            var placement = new WidgetPlacement();
            placement.Options["skin"] = "Hologram";
            CollectionAssert.AreEqual(new[] { "Bars" }, Skin.Chosen(placement));
        }
    }
}
