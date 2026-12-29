using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ScanSessionTests
    {
        private const long T0 = 1_000_000;
        private const long Duration = 1500;
        private const float Tol = 0.0001f;

        private static ScanSession Locked()
        {
            var s = new ScanSession(Duration);
            s.Tick(true, false, T0);
            return s;
        }

        private static ScanSession Scanning()
        {
            var s = Locked();
            s.Tick(true, true, T0);
            return s;
        }

        private static ScanSession Complete()
        {
            var s = Scanning();
            s.Tick(true, true, T0 + Duration);
            return s;
        }

        private static void Expect(ScanSession s, ScanPhase phase, float progress)
        {
            Assert.AreEqual(phase, s.Phase);
            Assert.AreEqual(progress, s.Progress, Tol);
        }

        [Test]
        public void StartsSearching()
        {
            Expect(new ScanSession(Duration), ScanPhase.Searching, 0f);
        }

        [Test]
        public void SearchingAndLockedFollowTheTarget()
        {
            var s = Locked();
            Expect(s, ScanPhase.Locked, 0f);

            s.Tick(false, false, T0 + 10);
            Expect(s, ScanPhase.Searching, 0f);

            s.Tick(true, false, T0 + 20);
            Expect(s, ScanPhase.Locked, 0f);
        }

        [Test]
        public void PressingWithoutATargetDoesNothing()
        {
            var s = new ScanSession(Duration);

            s.Tick(false, true, T0);

            Expect(s, ScanPhase.Searching, 0f);
        }

        [Test]
        public void TriggerHeldWhenTheTargetLocksMustBeReleasedFirst()
        {
            var s = new ScanSession(Duration);
            s.Tick(false, true, T0);
            s.Tick(true, true, T0 + 10);
            s.Tick(true, true, T0 + 20);
            Expect(s, ScanPhase.Locked, 0f);

            s.Tick(true, false, T0 + 30);
            s.Tick(true, true, T0 + 40);

            Expect(s, ScanPhase.Scanning, 0f);
        }

        [Test]
        public void PressOnTheTickTheTargetLocksDoesNotScan()
        {
            var s = new ScanSession(Duration);

            s.Tick(true, true, T0);
            s.Tick(true, true, T0 + 10);

            Expect(s, ScanPhase.Locked, 0f);
        }

        [Test]
        public void ProgressFollowsTheClockThenCompletes()
        {
            var s = Scanning();
            Expect(s, ScanPhase.Scanning, 0f);

            s.Tick(true, true, T0 + Duration / 2);
            Expect(s, ScanPhase.Scanning, 0.5f);

            s.Tick(true, true, T0 + Duration - 1);
            Assert.AreEqual(ScanPhase.Scanning, s.Phase);

            s.Tick(true, true, T0 + Duration);
            Expect(s, ScanPhase.Complete, 1f);
        }

        [Test]
        public void ALongGapCompletesWithProgressClamped()
        {
            var s = Scanning();

            s.Tick(true, true, T0 + 60_000);

            Expect(s, ScanPhase.Complete, 1f);
        }

        [Test]
        public void ReleasingReturnsToLockedAndAPressStartsOver()
        {
            var s = Scanning();
            s.Tick(true, true, T0 + 1000);

            s.Tick(true, false, T0 + 1100);
            Expect(s, ScanPhase.Locked, 0f);

            s.Tick(true, true, T0 + 1200);
            s.Tick(true, true, T0 + 1200 + Duration / 2);
            Expect(s, ScanPhase.Scanning, 0.5f);
        }

        [Test]
        public void ReleasingAtTheLastMomentDoesNotComplete()
        {
            var s = Scanning();

            s.Tick(true, false, T0 + Duration);

            Expect(s, ScanPhase.Locked, 0f);
        }

        [Test]
        public void LosingTheTargetResetsAndTheHeldTriggerDoesNotRestart()
        {
            var s = Scanning();
            s.Tick(true, true, T0 + 1000);

            s.Tick(false, true, T0 + 1100);
            Expect(s, ScanPhase.Searching, 0f);

            s.Tick(true, true, T0 + 1200);
            s.Tick(true, true, T0 + 1300);
            Expect(s, ScanPhase.Locked, 0f);
        }

        [Test]
        public void CompleteStaysWhateverTheTargetAndTriggerDo()
        {
            var s = Complete();

            s.Tick(false, false, T0 + 2000);
            s.Tick(true, true, T0 + 2100);
            s.Tick(false, true, T0 + 2200);

            Expect(s, ScanPhase.Complete, 1f);
        }

        [Test]
        public void DismissWithTheTriggerHeldNeedsAReleaseBeforeTheNextScan()
        {
            var s = Complete();

            s.Dismiss();
            Expect(s, ScanPhase.Searching, 0f);

            s.Tick(true, true, T0 + 2000);
            s.Tick(true, true, T0 + 2100);
            Expect(s, ScanPhase.Locked, 0f);

            s.Tick(true, false, T0 + 2200);
            s.Tick(true, true, T0 + 2300);
            Expect(s, ScanPhase.Scanning, 0f);
        }

        [Test]
        public void DismissWhileScanningCancels()
        {
            var s = Scanning();
            s.Tick(true, true, T0 + 1000);

            s.Dismiss();

            Expect(s, ScanPhase.Searching, 0f);
        }

        [Test]
        public void ClockGoingBackwardsGivesNoProgressAndStillCompletesLater()
        {
            var s = Scanning();
            s.Tick(true, true, T0 + 1000);

            s.Tick(true, true, T0 - 10_000);
            Expect(s, ScanPhase.Scanning, 0f);

            s.Tick(true, true, T0 - 10_000 + Duration);
            Expect(s, ScanPhase.Complete, 1f);
        }
    }
}
