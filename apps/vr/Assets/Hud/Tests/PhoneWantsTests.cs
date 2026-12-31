using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class PhoneWantsTests
    {
        private static PhoneWants For(params string[] ids)
        {
            return PhoneWants.For(ids, true, true);
        }

        [Test]
        public void EachWidgetAsksForItsGroups()
        {
            CollectionAssert.AreEqual(new[] { "location" }, For("location").Groups);
            CollectionAssert.AreEqual(new[] { "location", "steps" }, For("motion").Groups);
            CollectionAssert.AreEqual(new[] { "battery", "signal" }, For("phone").Groups);
            CollectionAssert.AreEqual(new[] { "location", "heading" }, For("heading").Groups);
            CollectionAssert.AreEqual(new[] { "location" }, For("weather").Groups);
            CollectionAssert.IsEmpty(For("clock").Groups);
        }

        [Test]
        public void GroupsComeOnceEachInOrderWhateverTheCase()
        {
            var wants = For("Phone", "HEADING", "motion", "location", "motion");

            CollectionAssert.AreEqual(PhoneGroups.All, wants.Groups);
        }

        [Test]
        public void TogglesOnlyEverRemove()
        {
            CollectionAssert.IsEmpty(PhoneWants.For(new[] { "heading", "weather" }, false, false).Groups);
            CollectionAssert.IsEmpty(For().Groups);
        }

        [Test]
        public void SlowOnlyWhenTheWeatherAloneWantsTheLocation()
        {
            Assert.IsTrue(For("weather").Slow);
            Assert.IsTrue(For("weather", "phone").Slow);
            Assert.IsTrue(PhoneWants.For(new[] { "weather", "heading" }, true, false).Slow);
            Assert.IsFalse(For("weather", "location").Slow);
            Assert.IsFalse(For("weather", "heading").Slow);
            Assert.IsFalse(For("phone").Slow);
        }

        [Test]
        public void Same_ComparesGroupsAndRate()
        {
            Assert.IsTrue(For("motion").Same(For("motion", "location")));
            Assert.IsFalse(For("weather").Same(For("location")));
            Assert.IsFalse(For("phone").Same(For("location")));
            Assert.IsFalse(For("phone").Same(null));
        }
    }
}
