using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class NorthCorrectionTests
    {
        private NorthCorrection _north;
        private long _now;

        [SetUp]
        public void SetUp()
        {
            _north = new NorthCorrection(false);
            _now = 1000000;
        }

        private PhoneLocation Fix(double speed = 1.4, double? accuracy = 5, double? course = 0)
        {
            return new PhoneLocation
            {
                SpeedMps = speed, AccuracyM = accuracy, CourseDeg = course, FixMs = _now, FixUtcMs = _now
            };
        }

        /// <summary>One walking sample, a second after the last: with course 0 it is the head yaw.</summary>
        private bool Step(float sample)
        {
            _now += 1000;
            return _north.AddFix(sample, Fix(), _now);
        }

        private void Walk(float sample, int steps = 8)
        {
            for (int i = 0; i < steps; i++) Step(sample);
        }

        private void Align(float north)
        {
            Assert.IsTrue(_north.Align(north, new PhoneHeading { TrueDeg = 0 }));
        }

        private void AssertNorth(float expected)
        {
            float actual = _north.NorthYaw(123f, true);
            Assert.AreEqual(0f, HeadingMath.DeltaDegrees(expected, actual), 0.01f, "north " + actual);
        }

        [Test]
        public void Align_WrapsAcrossZero()
        {
            Assert.IsTrue(_north.Align(10f, new PhoneHeading { MagneticDeg = 350 }));

            AssertNorth(20f);
            Assert.AreEqual(NorthSource.Aligned, _north.Source(true));
        }

        [Test]
        public void Align_PrefersTrueNorthAndNeedsABearing()
        {
            Assert.IsFalse(_north.Align(10f, null));
            Assert.IsFalse(_north.Align(10f, new PhoneHeading()));
            _north.Align(100f, new PhoneHeading { MagneticDeg = 50, TrueDeg = 40 });

            AssertNorth(60f);
        }

        [Test]
        public void Walking_FindsNorthFromEightAgreeingSamplesAcrossZero()
        {
            for (int i = 0; i < 7; i++) Step(i % 2 == 0 ? 352f : 8f);
            Assert.AreEqual(NorthSource.None, _north.Source(true));

            Assert.IsTrue(Step(8f));

            AssertNorth(0f);
            Assert.AreEqual(NorthSource.Walking, _north.Source(true));
        }

        [Test]
        public void Walking_WaitsWhileSamplesDisagree()
        {
            Walk(90f, 4);
            Walk(140f, 4);

            Assert.AreEqual(NorthSource.None, _north.Source(true));
        }

        [Test]
        public void Walking_NudgesAcrossZeroByAShareOfTheError()
        {
            Align(359.8f);
            Step(5f);

            AssertNorth(0.06f);
        }

        [Test]
        public void Walking_NudgesByAtMostADegree()
        {
            Align(100f);
            Step(140f);

            AssertNorth(101f);
        }

        [Test]
        public void Walking_IgnoresLookingSideways()
        {
            Align(100f);

            Assert.IsFalse(Step(190f));
            AssertNorth(100f);
        }

        [Test]
        public void Walking_AnAlignedNorthNeverJumps()
        {
            Align(100f);
            Walk(200f, 12);

            AssertNorth(100f);
        }

        [Test]
        public void Walking_AWalkedNorthJumpsAfterATrackingReset()
        {
            Walk(90f);
            Walk(200f);

            AssertNorth(200f);
        }

        [Test]
        public void Walking_AWalkedNorthStaysWhenOnlyTheLatestSampleIsFarOff()
        {
            Walk(90f);
            Walk(125f, 7);    // within 45 degrees, so north creeps a degree each time, to 97

            // 48 degrees off north, but the agreeing window's mean, 127.5, is only 30.5 off.
            Assert.IsFalse(Step(145f));
            AssertNorth(97f);
        }

        [TestCase(0.99)]
        [TestCase(4.01)]
        [TestCase(20)]
        public void Walking_IgnoresSpeedsOfStandingAndVehicles(double speed)
        {
            for (int i = 0; i < 8; i++)
            {
                _now += 1000;
                _north.AddFix(90f, Fix(speed), _now);
            }

            Assert.AreEqual(NorthSource.None, _north.Source(true));
        }

        [Test]
        public void Walking_IgnoresPoorOldAndCourselessFixes()
        {
            Align(100f);
            _now += 100000;

            Assert.IsFalse(_north.AddFix(110f, Fix(accuracy: 20.1), _now));
            Assert.IsFalse(_north.AddFix(110f, Fix(accuracy: null), _now));
            Assert.IsFalse(_north.AddFix(110f, Fix(course: null), _now));
            Assert.IsFalse(_north.AddFix(110f, Fix(), _now + 5001));
            Assert.IsTrue(_north.AddFix(110f, Fix(accuracy: 20), _now + 5000));
        }

        [Test]
        public void Walking_CountsAFixSentAgainOnce()
        {
            var fix = Fix();
            for (int i = 0; i < 8; i++) _north.AddFix(90f, fix, _now + i * 500);

            Assert.AreEqual(NorthSource.None, _north.Source(true));
        }

        [Test]
        public void Walking_StartsAgainAfterALongGap()
        {
            Walk(90f, 4);
            _now += 9001;    // with the next step, just over 10 s
            Walk(90f, 4);

            Assert.AreEqual(NorthSource.None, _north.Source(true));
        }

        [Test]
        public void Walking_StartsAgainWhenTimeGoesBack()
        {
            Walk(90f, 4);
            _now -= 60000;
            Walk(90f, 4);

            Assert.AreEqual(NorthSource.None, _north.Source(true));
        }

        [Test]
        public void SetByHand_DropsThePhoneNorthAndBlocksWalkingUntilAlign()
        {
            Walk(90f);
            _north.SetByHand();
            Walk(200f);

            Assert.AreEqual(NorthSource.ByHand, _north.Source(true));
            AssertNorth(123f);

            Align(100f);
            Step(110f);
            AssertNorth(100.5f);
        }

        [Test]
        public void ForgetPhone_KeepsTheNorthSetByHand()
        {
            _north.SetByHand();
            _north.ForgetPhone();

            Assert.AreEqual(NorthSource.ByHand, _north.Source(true));
            AssertNorth(123f);
        }

        [Test]
        public void SetByHandAtStart_BlocksWalking()
        {
            _north = new NorthCorrection(true);
            Walk(90f);

            Assert.AreEqual(NorthSource.ByHand, _north.Source(true));
        }

        [Test]
        public void PhoneOff_UsesTheNorthSetByHand()
        {
            Align(100f);

            Assert.AreEqual(123f, _north.NorthYaw(123f, false));
            Assert.AreEqual(NorthSource.None, _north.Source(false));
        }
    }
}
