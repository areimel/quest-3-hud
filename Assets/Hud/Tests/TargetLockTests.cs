using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class TargetLockTests
    {
        private const long T0 = 1_000_000;
        private const float Tol = 0.0001f;

        private static Detection Box(float x, float y, float w, float h, int classId = 1, float confidence = 0.9f) =>
            new Detection { ClassId = classId, Confidence = confidence, X = x, Y = y, Width = w, Height = h };

        private static List<Detection> List(params Detection[] items) => new List<Detection>(items);

        private static void Aim(TargetLock target, long nowMs, params Detection[] items) =>
            target.Update(List(items), 0.5f, 0.5f, nowMs);

        private static int Pick(params Detection[] items) => TargetPicker.Pick(List(items), 0.5f, 0.5f, 0.12f);

        [Test]
        public void Pick_NothingToChooseFrom_IsNone()
        {
            Assert.AreEqual(-1, Pick());
            Assert.AreEqual(-1, TargetPicker.Pick(null, 0.5f, 0.5f, 0.12f));
        }

        [Test]
        public void Pick_PrefersTheSmallestBoxUnderTheReticle()
        {
            Assert.AreEqual(1, Pick(Box(0.5f, 0.5f, 0.8f, 0.8f), Box(0.55f, 0.5f, 0.2f, 0.2f), Box(0.5f, 0.5f, 0.4f, 0.4f)));
        }

        [Test]
        public void Pick_ABoxUnderTheReticleBeatsANearerCentre()
        {
            Assert.AreEqual(1, Pick(Box(0.56f, 0.5f, 0.05f, 0.05f), Box(0.75f, 0.5f, 0.6f, 0.6f)));
        }

        [Test]
        public void Pick_OtherwiseTheNearestCentreWithinReach()
        {
            Assert.AreEqual(1, Pick(Box(0.6f, 0.5f, 0.05f, 0.05f), Box(0.5f, 0.43f, 0.05f, 0.05f)));
        }

        [Test]
        public void Pick_TooFarAway_IsNone()
        {
            Assert.AreEqual(-1, Pick(Box(0.7f, 0.5f, 0.05f, 0.05f)));
        }

        [Test]
        public void Update_FirstAcquisitionSnaps()
        {
            var target = new TargetLock();
            Assert.IsFalse(target.HasTarget);

            Aim(target, T0, Box(0.52f, 0.48f, 0.2f, 0.3f, classId: 4));

            Assert.IsTrue(target.HasTarget);
            Assert.AreEqual(4, target.Target.ClassId);
            Assert.AreEqual(0.52f, target.Target.X, Tol);
            Assert.AreEqual(0.48f, target.Target.Y, Tol);
            Assert.AreEqual(0.2f, target.Target.Width, Tol);
            Assert.AreEqual(0.3f, target.Target.Height, Tol);
        }

        [Test]
        public void Update_SameObjectIsSmoothed()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f, confidence: 0.6f));

            Aim(target, T0 + 200, Box(0.54f, 0.48f, 0.24f, 0.16f, confidence: 0.8f));

            Assert.AreEqual(0.52f, target.Target.X, Tol);
            Assert.AreEqual(0.49f, target.Target.Y, Tol);
            Assert.AreEqual(0.22f, target.Target.Width, Tol);
            Assert.AreEqual(0.18f, target.Target.Height, Tol);
            Assert.AreEqual(0.8f, target.Target.Confidence, Tol);
        }

        [Test]
        public void Update_KeepsTheLockedObjectOverASmallerNewBox()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.4f, 0.4f, classId: 1));

            Aim(target, T0 + 200, Box(0.5f, 0.5f, 0.1f, 0.1f, classId: 2), Box(0.5f, 0.5f, 0.4f, 0.4f, classId: 1));

            Assert.AreEqual(1, target.Target.ClassId);
        }

        [Test]
        public void Update_KeepsTheObjectWhileItsCentreIsStillWithinReach()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.53f, 0.5f, 0.1f, 0.1f, classId: 1));

            // Just off the reticle, while another box now covers it.
            Aim(target, T0 + 200, Box(0.56f, 0.5f, 0.1f, 0.1f, classId: 1), Box(0.5f, 0.5f, 0.4f, 0.4f, classId: 2));

            Assert.AreEqual(1, target.Target.ClassId);
            Assert.AreEqual(0.545f, target.Target.X, Tol);
        }

        [Test]
        public void Update_SwitchesWhenTheObjectCanNoLongerBeAimedAt()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 1));

            Aim(target, T0 + 200, Box(0.65f, 0.5f, 0.2f, 0.2f, classId: 1), Box(0.5f, 0.55f, 0.2f, 0.2f, classId: 2));

            Assert.AreEqual(2, target.Target.ClassId);
            Assert.AreEqual(0.55f, target.Target.Y, Tol);
        }

        [Test]
        public void Update_SameClassWithoutOverlapIsANewObjectAndSnaps()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.44f, 0.5f, 0.08f, 0.08f));

            Aim(target, T0 + 200, Box(0.56f, 0.5f, 0.08f, 0.08f));

            Assert.AreEqual(0.56f, target.Target.X, Tol);
        }

        [Test]
        public void Update_HoldsALostTargetForTheGracePeriodThenDropsIt()
        {
            var target = new TargetLock(graceMs: 600);
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Aim(target, T0 + 599);
            Assert.IsTrue(target.HasTarget);
            Assert.AreEqual(0.5f, target.Target.X, Tol);

            Aim(target, T0 + 600);
            Assert.IsFalse(target.HasTarget);
        }

        [Test]
        public void Update_SeeingTheTargetAgainRestartsTheGracePeriod()
        {
            var target = new TargetLock(graceMs: 600);
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));
            Aim(target, T0 + 400);
            Aim(target, T0 + 500, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Aim(target, T0 + 1000);

            Assert.IsTrue(target.HasTarget);
        }

        [Test]
        public void Update_ClockGoingBackwardsRestartsTheGracePeriod()
        {
            var target = new TargetLock(graceMs: 600);
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Aim(target, T0 - 10_000);
            Assert.IsTrue(target.HasTarget);

            Aim(target, T0 - 9_400);
            Assert.IsFalse(target.HasTarget);
        }

        [Test]
        public void Update_MaxDistanceCanBeTuned()
        {
            var target = new TargetLock(maxDistance: 0.3f);

            Aim(target, T0, Box(0.7f, 0.5f, 0.05f, 0.05f));

            Assert.IsTrue(target.HasTarget);
        }

        [Test]
        public void Clear_DropsTheTargetAndTheNextOneSnaps()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            target.Clear();
            Assert.IsFalse(target.HasTarget);

            Aim(target, T0 + 100, Box(0.54f, 0.5f, 0.2f, 0.2f));
            Assert.AreEqual(0.54f, target.Target.X, Tol);
        }
    
        [Test]
        public void LockIdChangesOnlyWhenTheLockMovesToAnotherObject()
        {
            var targetLock = new TargetLock();
            var cup = new Detection { ClassId = 1, Confidence = 0.9f, X = 0.5f, Y = 0.5f, Width = 0.2f, Height = 0.2f };
            targetLock.Update(new List<Detection> { cup }, 0.5f, 0.5f, 0);
            int first = targetLock.LockId;

            cup.X = 0.52f;
            targetLock.Update(new List<Detection> { cup }, 0.5f, 0.5f, 100);
            Assert.AreEqual(first, targetLock.LockId);

            var other = new Detection { ClassId = 1, Confidence = 0.9f, X = 0.5f, Y = 0.5f, Width = 0.02f, Height = 0.02f };
            targetLock.Update(new List<Detection> { other }, 0.5f, 0.5f, 200);
            Assert.AreNotEqual(first, targetLock.LockId);
        }
    }
}
