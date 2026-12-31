using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>The phone monitor and the presence rule.</summary>
    public class PhoneMonitorTests
    {
        private const long Now = 1000000;

        private PhoneMonitor _monitor;
        private PhonePresence _presence;

        [SetUp]
        public void SetUp()
        {
            _monitor = new PhoneMonitor();
            _presence = new PhonePresence();
        }

        private static PhoneSnapshot Battery(int percent)
        {
            return new PhoneSnapshot { Battery = new PhoneBattery { Percent = percent } };
        }

        private PhoneNews Update(PhoneLinkState state, long atMs)
        {
            return _presence.Update(state, atMs);
        }

        [Test]
        public void Add_ReplacesOnlyTheGroupsPresent()
        {
            _monitor.Add(new PhoneSnapshot
            {
                Battery = new PhoneBattery { Percent = 50, Charging = true },
                Steps = new PhoneSteps { Today = 10 }
            }, Now);

            var message = Battery(49);
            message.AtMs = 77;
            _monitor.Add(message, Now + 1000);

            Assert.AreEqual(49, _monitor.Latest.Battery.Percent);
            Assert.IsNull(_monitor.Latest.Battery.Charging);
            Assert.AreEqual(10, _monitor.Latest.Steps.Today);
            Assert.AreEqual(77, _monitor.Latest.AtMs);
        }

        [Test]
        public void Add_PlacesTheFixOnTheHeadsetClock()
        {
            _monitor.Add(new PhoneSnapshot { AtMs = 9000, Location = new PhoneLocation { FixMs = 6000 } }, Now);

            Assert.AreEqual(Now - 3000, _monitor.Latest.Location.FixUtcMs);
        }

        [Test]
        public void Add_TakesAFixWithoutATimeOrFromTheFutureAsNew()
        {
            _monitor.Add(new PhoneSnapshot { AtMs = 9000, Location = new PhoneLocation() }, Now);
            Assert.AreEqual(Now, _monitor.Latest.Location.FixUtcMs);

            _monitor.Add(new PhoneSnapshot { AtMs = 9000, Location = new PhoneLocation { FixMs = 9500 } }, Now);
            Assert.AreEqual(Now, _monitor.Latest.Location.FixUtcMs);
        }

        [Test]
        public void Add_APositionRepeatedWithoutAFixTimeKeepsItsFirstTime()
        {
            var message = new Func<double, PhoneSnapshot>(lat => new PhoneSnapshot
            {
                Location = new PhoneLocation { Lat = lat, Lon = 20 }
            });

            _monitor.Add(message(10), Now);
            _monitor.Add(message(10), Now + 1000);
            Assert.AreEqual(Now, _monitor.Latest.Location.FixUtcMs, "The same position is not a new fix.");

            _monitor.Add(message(10.5), Now + 2000);
            Assert.AreEqual(Now + 2000, _monitor.Latest.Location.FixUtcMs, "A moved position is a new fix.");
        }

        [Test]
        public void Tick_DropsAGroupExactlyWhenItGoesStale()
        {
            _monitor.Add(Battery(50), Now);
            var before = _monitor.Latest;

            _monitor.Tick(Now + PhoneMonitor.StaleAfterMs - 1);
            Assert.AreSame(before, _monitor.Latest);

            _monitor.Tick(Now + PhoneMonitor.StaleAfterMs);
            Assert.AreNotSame(before, _monitor.Latest);
            Assert.IsNull(_monitor.Latest.Battery);
        }

        [Test]
        public void Tick_AgesEachGroupByItself()
        {
            _monitor.Add(Battery(50), Now);
            _monitor.Add(new PhoneSnapshot { Steps = new PhoneSteps { Today = 1 } }, Now + 3000);

            _monitor.Tick(Now + 5000);

            Assert.IsNull(_monitor.Latest.Battery);
            Assert.IsNotNull(_monitor.Latest.Steps);
        }

        [Test]
        public void Tick_CountsAfreshWhenTheClockIsSetBack()
        {
            _monitor.Add(Battery(50), Now);

            _monitor.Tick(Now - 600000);
            Assert.IsNotNull(_monitor.Latest.Battery);

            _monitor.Tick(Now - 600000 + PhoneMonitor.StaleAfterMs);
            Assert.IsNull(_monitor.Latest.Battery);
        }

        [Test]
        public void Clear_EmptiesAndPublishesOnlyWhenSomethingWasHeld()
        {
            var empty = _monitor.Latest;
            _monitor.Clear();
            Assert.AreSame(empty, _monitor.Latest);

            _monitor.Add(Battery(50), Now);
            _monitor.Clear();
            Assert.IsNull(_monitor.Latest.Battery);
        }

        [Test]
        public void Presence_ConnectingIsNewsOnce()
        {
            Assert.AreEqual(PhoneNews.Connected, Update(PhoneLinkState.Connected, Now));
            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.Connected, Now + 1));
            Assert.IsTrue(_presence.IsPresent);
        }

        [Test]
        public void Presence_AFirstStateOtherThanConnectedIsNoNews()
        {
            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.Offline, Now));
            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.Offline, Now + PhonePresence.GraceMs));
            Assert.IsFalse(_presence.IsPresent);
        }

        [Test]
        public void Presence_AShortDropGoesUnnoticed()
        {
            Update(PhoneLinkState.Connected, Now);
            Update(PhoneLinkState.Offline, Now + 1000);
            Update(PhoneLinkState.Offline, Now + 1000 + PhonePresence.GraceMs - 1);
            Assert.IsTrue(_presence.IsPresent);

            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.Connected, Now + 8000));
        }

        [Test]
        public void Presence_ALongDropIsNewsOnce()
        {
            Update(PhoneLinkState.Connected, Now);
            Update(PhoneLinkState.Offline, Now);

            Assert.AreEqual(PhoneNews.Disconnected, Update(PhoneLinkState.Offline, Now + PhonePresence.GraceMs));
            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.Offline, Now + 60000));
            Assert.IsFalse(_presence.IsPresent);
        }

        [Test]
        public void Presence_UnpairingEndsItAtOnceWithoutNews()
        {
            Update(PhoneLinkState.Connected, Now);

            Assert.AreEqual(PhoneNews.None, Update(PhoneLinkState.NotPaired, Now));
            Assert.IsFalse(_presence.IsPresent);
        }

        [Test]
        public void Presence_AClockSetBackRestartsTheGraceTime()
        {
            Update(PhoneLinkState.Connected, Now);
            Update(PhoneLinkState.Offline, Now);
            Update(PhoneLinkState.Offline, Now - 600000);

            Assert.AreEqual(PhoneNews.Disconnected,
                Update(PhoneLinkState.Offline, Now - 600000 + PhonePresence.GraceMs));
        }
    }
}
