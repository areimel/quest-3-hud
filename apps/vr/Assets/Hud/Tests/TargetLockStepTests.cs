using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class TargetLockStepTests
    {
        private const long T0 = 1_000_000;
        private const float Tol = 0.0001f;

        private static Detection Box(float x, float y, float w, float h, int classId = 1, float confidence = 0.9f) =>
            new Detection { ClassId = classId, Confidence = confidence, X = x, Y = y, Width = w, Height = h };

        private static List<Detection> List(params Detection[] items) => new List<Detection>(items);

        private static void Aim(TargetLock target, long nowMs, params Detection[] items) =>
            target.Update(List(items), 0.5f, 0.5f, nowMs);

        [Test]
        public void Last_Kept_ReportsMoveAndResize()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Aim(target, T0 + 200, Box(0.53f, 0.54f, 0.24f, 0.2f), Box(0.9f, 0.9f, 0.05f, 0.05f, classId: 2));

            Assert.AreEqual(LockChange.Kept, target.Last.Change);
            Assert.AreEqual(LockReason.None, target.Last.Reason);
            Assert.AreEqual(0.05f, target.Last.MovedBy, Tol);
            Assert.AreEqual(0.2f, target.Last.ResizedBy, Tol);
            Assert.AreEqual(2, target.Last.Boxes);
            Assert.AreEqual(1, target.Last.SameClassBoxes);
            Assert.Greater(target.Last.BestIou, TargetLock.SameObjectIou);
        }

        [Test]
        public void Last_Acquired()
        {
            var target = new TargetLock();
            Aim(target, T0);
            Assert.AreEqual(LockChange.None, target.Last.Change);
            Assert.AreEqual(LockReason.None, target.Last.Reason);

            Aim(target, T0 + 200, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Assert.AreEqual(LockChange.Acquired, target.Last.Change);
            Assert.AreEqual(LockReason.None, target.Last.Reason);
            Assert.AreEqual(1, target.Last.Boxes);
            Assert.AreEqual(0, target.Last.SameClassBoxes);
            Assert.AreEqual(0f, target.Last.BestIou);
            Assert.AreEqual(0, target.Last.HeldMs);
        }

        [Test]
        public void Last_Switched_ClassChanged()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 1));

            Aim(target, T0 + 200, Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 2));

            Assert.AreEqual(LockChange.Switched, target.Last.Change);
            Assert.AreEqual(LockReason.ClassChanged, target.Last.Reason);
            Assert.AreEqual(1f, target.Last.BestIou, Tol);
            Assert.AreEqual(0, target.Last.SameClassBoxes);
            Assert.AreEqual(0, target.Last.HeldMs);
        }

        [Test]
        public void Last_Switched_OverlapTooLow()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.44f, 0.5f, 0.08f, 0.08f));

            Aim(target, T0 + 200, Box(0.56f, 0.5f, 0.08f, 0.08f));

            Assert.AreEqual(LockChange.Switched, target.Last.Change);
            Assert.AreEqual(LockReason.OverlapTooLow, target.Last.Reason);
            Assert.AreEqual(1, target.Last.SameClassBoxes);
            Assert.AreEqual(0f, target.Last.BestIou);
        }

        [Test]
        public void Last_Switched_NoBoxNearAim()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 1));

            Aim(target, T0 + 200, Box(0.85f, 0.5f, 0.2f, 0.2f, classId: 1), Box(0.57f, 0.5f, 0.05f, 0.05f, classId: 2));

            Assert.AreEqual(LockChange.Switched, target.Last.Change);
            Assert.AreEqual(LockReason.NoBoxNearAim, target.Last.Reason);
            Assert.AreEqual(0.0625f, target.Last.BestIou, Tol);
            Assert.AreEqual(2, target.Last.Boxes);
        }

        [Test]
        public void Last_Holding_DuringGrace()
        {
            var target = new TargetLock(graceMs: 600);
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            target.Update(null, 0.5f, 0.5f, T0 + 200);

            Assert.IsTrue(target.HasTarget);
            Assert.AreEqual(LockChange.None, target.Last.Change);
            Assert.AreEqual(LockReason.NoBoxNearAim, target.Last.Reason);
            Assert.AreEqual(0, target.Last.Boxes);
            Assert.AreEqual(0f, target.Last.BestIou);
            Assert.AreEqual(200, target.Last.HeldMs);
        }

        [Test]
        public void Last_Lost_GraceExpired()
        {
            var target = new TargetLock(graceMs: 600);
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));

            Aim(target, T0 + 600);

            Assert.AreEqual(LockChange.Lost, target.Last.Change);
            Assert.AreEqual(LockReason.GraceExpired, target.Last.Reason);
            Assert.AreEqual(600, target.Last.HeldMs);
        }

        [Test]
        public void Last_Lost_Cleared()
        {
            var target = new TargetLock();
            Aim(target, T0, Box(0.5f, 0.5f, 0.2f, 0.2f));
            Aim(target, T0 + 300, Box(0.5f, 0.5f, 0.2f, 0.2f));

            target.Clear();

            Assert.AreEqual(LockChange.Lost, target.Last.Change);
            Assert.AreEqual(LockReason.Cleared, target.Last.Reason);
            Assert.AreEqual(300, target.Last.HeldMs);

            target.Clear();

            Assert.AreEqual(LockChange.None, target.Last.Change);
            Assert.AreEqual(LockReason.None, target.Last.Reason);
        }

        [Test]
        public void Last_HeldMs_CountsFromTheLock()
        {
            var target = new TargetLock(graceMs: 600);
            Detection cup = Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 1);
            Detection book = Box(0.5f, 0.5f, 0.2f, 0.2f, classId: 2);

            Aim(target, T0, cup);
            Aim(target, T0 + 200, cup);
            Assert.AreEqual(200, target.Last.HeldMs);

            Aim(target, T0 + 500);
            Assert.AreEqual(500, target.Last.HeldMs);

            Aim(target, T0 + 700, book);
            Assert.AreEqual(0, target.Last.HeldMs);

            Aim(target, T0 + 900, book);
            Assert.AreEqual(200, target.Last.HeldMs);
        }

        [Test]
        public void ExistingBehaviour_IsUnchanged()
        {
            Detection[][] results = Sequence();
            Assert.AreEqual(30, results.Length);

            var expected = new ReferenceLock();
            var actual = new TargetLock();
            long now = T0;

            for (int i = 0; i < results.Length; i++)
            {
                now += i == 27 ? -5_000 : 200; // one step with the clock set backwards
                if (i == 23)
                {
                    expected.Clear();
                    actual.Clear();
                }

                var list = results[i] == null ? null : List(results[i]);
                expected.Update(list, 0.5f, 0.5f, now);
                actual.Update(list, 0.5f, 0.5f, now);

                Assert.AreEqual(expected.HasTarget, actual.HasTarget, $"HasTarget at step {i}");
                Assert.AreEqual(expected.LockId, actual.LockId, $"LockId at step {i}");
                Assert.AreEqual(expected.Target, actual.Target, $"Target at step {i}");
            }
        }

        private static Detection[][] Sequence()
        {
            Detection cup = Box(0.5f, 0.5f, 0.2f, 0.2f);
            Detection neighbour = Box(0.57f, 0.5f, 0.08f, 0.08f);
            Detection far = Box(0.9f, 0.9f, 0.05f, 0.05f);
            Detection[] none = new Detection[0];

            return new[]
            {
                // Acquire, then drift.
                new[] { cup },
                new[] { Box(0.52f, 0.5f, 0.2f, 0.2f) },
                new[] { Box(0.54f, 0.51f, 0.22f, 0.2f) },
                new[] { Box(0.56f, 0.52f, 0.22f, 0.18f), far },
                none,
                new[] { Box(0.55f, 0.52f, 0.2f, 0.2f) },
                // The class flips and flips back.
                new[] { Box(0.55f, 0.52f, 0.2f, 0.2f, classId: 2) },
                new[] { Box(0.55f, 0.52f, 0.2f, 0.2f) },
                new[] { Box(0.53f, 0.5f, 0.2f, 0.2f), Box(0.5f, 0.5f, 0.05f, 0.05f, classId: 3) },
                // A gap longer than the grace period.
                none,
                null,
                none,
                none,
                new[] { far },
                new[] { cup },
                // A neighbour takes over.
                new[] { cup, neighbour },
                new[] { neighbour },
                new[] { neighbour, Box(0.4f, 0.5f, 0.2f, 0.2f) },
                new[] { Box(0.64f, 0.5f, 0.08f, 0.08f), Box(0.46f, 0.5f, 0.1f, 0.1f, classId: 2) },
                new[] { Box(0.47f, 0.51f, 0.1f, 0.12f, classId: 2), Box(0.5f, 0.5f, 0.6f, 0.6f, classId: 3) },
                new[] { Box(0.5f, 0.5f, 0.6f, 0.6f, classId: 3) },
                new[] { far },
                new[] { Box(0.5f, 0.5f, 0.58f, 0.62f, classId: 3), cup },
                // Cleared before this one.
                new[] { Box(0.51f, 0.5f, 0.2f, 0.2f), Box(0.5f, 0.5f, 0.6f, 0.6f, classId: 3) },
                new[] { Box(0.6f, 0.5f, 0.2f, 0.2f) },
                new[] { Box(0.7f, 0.5f, 0.2f, 0.2f) },
                none,
                none, // clock goes backwards here
                none,
                new[] { cup },
            };
        }

        /// <summary>The lock's decisions as they were before it reported reasons, kept to compare against.</summary>
        private sealed class ReferenceLock
        {
            private const float MaxDistance = 0.12f;
            private const long GraceMs = 600;
            private long _lastSeenMs;

            public bool HasTarget { get; private set; }

            public int LockId { get; private set; }

            public Detection Target { get; private set; }

            public void Update(IReadOnlyList<Detection> detections, float reticleX, float reticleY, long nowMs)
            {
                int same = FindSame(detections, reticleX, reticleY);
                if (same >= 0)
                {
                    Target = Smooth(Target, detections[same]);
                    _lastSeenMs = nowMs;
                    return;
                }

                int pick = TargetPicker.Pick(detections, reticleX, reticleY, MaxDistance);
                if (pick >= 0)
                {
                    Target = detections[pick];
                    HasTarget = true;
                    LockId++;
                    _lastSeenMs = nowMs;
                    return;
                }

                if (!HasTarget) return;

                if (nowMs < _lastSeenMs) _lastSeenMs = nowMs;
                if (nowMs - _lastSeenMs >= GraceMs) Clear();
            }

            public void Clear()
            {
                HasTarget = false;
                Target = default;
                _lastSeenMs = 0;
            }

            private int FindSame(IReadOnlyList<Detection> detections, float reticleX, float reticleY)
            {
                if (!HasTarget || detections == null) return -1;

                int best = -1;
                float bestIou = 0f;
                for (int i = 0; i < detections.Count; i++)
                {
                    Detection d = detections[i];
                    if (d.ClassId != Target.ClassId) continue;
                    if (!d.Contains(reticleX, reticleY) && Distance(d, reticleX, reticleY) > MaxDistance) continue;

                    float iou = Detection.Iou(Target, d);
                    if (iou >= 0.3f && iou > bestIou)
                    {
                        best = i;
                        bestIou = iou;
                    }
                }

                return best;
            }

            private static double Distance(Detection d, float x, float y)
            {
                double dx = d.X - x;
                double dy = d.Y - y;
                return System.Math.Sqrt(dx * dx + dy * dy);
            }

            private static Detection Smooth(Detection from, Detection to)
            {
                to.X = from.X + (to.X - from.X) * 0.5f;
                to.Y = from.Y + (to.Y - from.Y) * 0.5f;
                to.Width = from.Width + (to.Width - from.Width) * 0.5f;
                to.Height = from.Height + (to.Height - from.Height) * 0.5f;
                return to;
            }
        }
    }
}
