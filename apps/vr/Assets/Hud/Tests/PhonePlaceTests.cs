using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class PhonePlaceTests
    {
        private const long Now = 100000000;

        private PhonePlace _place;
        private WeatherSettings _own;

        [SetUp]
        public void SetUp()
        {
            _place = new PhonePlace();
            _own = new WeatherSettings
            {
                PlaceName = "Home", Latitude = 1, Longitude = 2, HasLocation = true,
                Unit = TemperatureUnit.Fahrenheit
            };
        }

        private static PhoneLocation At(double lat, long fixUtcMs = Now, double? accuracy = 10)
        {
            return new PhoneLocation { Lat = lat, Lon = -1.54785, AccuracyM = accuracy, FixUtcMs = fixUtcMs };
        }

        [Test]
        public void NotInUse_GivesTheOwnSettingsThemselves()
        {
            Assert.AreSame(_own, _place.Effective(_own));
        }

        [Test]
        public void InUse_GivesARoundedCopyAndLeavesTheOwnSettingsAlone()
        {
            Assert.IsTrue(_place.Update(At(53.79648), Now));

            var effective = _place.Effective(_own);

            Assert.AreEqual(PhonePlace.Name, effective.PlaceName);
            Assert.AreEqual(53.80, effective.Latitude, 1e-9);
            Assert.AreEqual(-1.55, effective.Longitude, 1e-9);
            Assert.IsTrue(effective.HasLocation);
            Assert.AreEqual(TemperatureUnit.Fahrenheit, effective.Unit);
            Assert.AreEqual("Home", _own.PlaceName);
            Assert.AreEqual(1, _own.Latitude);
        }

        [Test]
        public void Update_MovesOnlyBeyondTwoKilometresFromThePlaceInUse()
        {
            _place.Update(At(53.0), Now);

            Assert.IsFalse(_place.Update(At(53.0179), Now));    // 1990 m
            Assert.IsTrue(_place.Update(At(53.0181), Now));     // 2013 m
        }

        [Test]
        public void Update_IgnoresUnusableFixes()
        {
            Assert.IsFalse(_place.Update(null, Now));
            Assert.IsFalse(_place.Update(new PhoneLocation { FixUtcMs = Now }, Now));
            Assert.IsFalse(_place.Update(At(53, accuracy: 5001), Now));
            Assert.IsFalse(_place.Update(At(53, Now - PhonePlace.FreshMs), Now));
            Assert.IsFalse(_place.InUse);

            Assert.IsTrue(_place.Update(At(53, accuracy: null), Now));
        }

        [Test]
        public void Update_EndsThePlaceWhenTheLastFixIsThirtyMinutesOld()
        {
            _place.Update(At(53), Now);

            Assert.IsFalse(_place.Update(null, Now + PhonePlace.FreshMs - 1));
            Assert.IsTrue(_place.Update(null, Now + PhonePlace.FreshMs));
            Assert.IsFalse(_place.InUse);
        }

        [Test]
        public void Update_EndsThePlaceAtOnceWhenNoPhoneIsPaired()
        {
            _place.Update(At(53), Now);

            Assert.IsTrue(_place.Update(At(53), Now, false));
            Assert.IsFalse(_place.InUse);
            Assert.IsFalse(_place.Update(At(53), Now, false));
        }

        [Test]
        public void Update_ANewFixInTheSameSpotKeepsThePlaceLonger()
        {
            _place.Update(At(53), Now);
            _place.Update(At(53, Now + 60000), Now + 60000);

            Assert.IsFalse(_place.Update(null, Now + PhonePlace.FreshMs));
        }

        [Test]
        public void Update_CountsAfreshWhenTheClockIsSetBack()
        {
            _place.Update(At(53), Now);
            _place.Update(null, Now - 7200000);

            Assert.IsTrue(_place.Update(null, Now - 7200000 + PhonePlace.FreshMs));
        }

        [Test]
        public void Clear_SaysWhetherAPlaceWasInUse()
        {
            Assert.IsFalse(_place.Clear());
            _place.Update(At(53), Now);

            Assert.IsTrue(_place.Clear());
            Assert.AreSame(_own, _place.Effective(_own));
        }
    }
}
