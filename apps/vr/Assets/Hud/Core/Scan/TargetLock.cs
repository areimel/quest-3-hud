using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Chooses which detection the reticle is aiming at.</summary>
    public static class TargetPicker
    {
        /// <summary>
        /// Index of the smallest box containing the reticle; else of the box whose centre is nearest
        /// the reticle, no further than maxDistance; else -1.
        /// </summary>
        public static int Pick(IReadOnlyList<Detection> detections, float reticleX, float reticleY, float maxDistance)
        {
            if (detections == null) return -1;

            int inside = -1;
            int near = -1;
            float smallest = float.MaxValue;
            double nearest = double.MaxValue;

            for (int i = 0; i < detections.Count; i++)
            {
                Detection d = detections[i];
                if (d.Contains(reticleX, reticleY) && d.Area < smallest)
                {
                    inside = i;
                    smallest = d.Area;
                }

                double distance = Distance(d, reticleX, reticleY);
                if (distance <= maxDistance && distance < nearest)
                {
                    near = i;
                    nearest = distance;
                }
            }

            return inside >= 0 ? inside : near;
        }

        /// <summary>Distance from the box centre to the point, in normalised image units.</summary>
        internal static double Distance(Detection d, float x, float y)
        {
            double dx = d.X - x;
            double dy = d.Y - y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>What the last call did to the lock.</summary>
    public enum LockChange { None, Kept, Acquired, Switched, Lost }

    /// <summary>Why it did it.</summary>
    public enum LockReason { None, NoBoxNearAim, OverlapTooLow, ClassChanged, GraceExpired, Cleared }

    /// <summary>A report of one <see cref="TargetLock.Update"/> or <see cref="TargetLock.Clear"/> call.</summary>
    public struct LockStep
    {
        public LockChange Change;

        public LockReason Reason;

        /// <summary>Best overlap of any box, of any class, with the old target.</summary>
        public float BestIou;

        /// <summary>Boxes of the old target's class; zero with no old target.</summary>
        public int SameClassBoxes;

        public int Boxes;

        /// <summary>When kept: distance from the smoothed centre to the new box's centre, before smoothing.</summary>
        public float MovedBy;

        /// <summary>When kept: change of area as a fraction of the smoothed area, before smoothing.</summary>
        public float ResizedBy;

        /// <summary>How long the current lock id has been held; for a lost lock, how long it was held.</summary>
        public long HeldMs;
    }

    /// <summary>
    /// Holds on to one object across detection results, so the bracket does not jump between boxes.
    /// Fed once per new detection result, not once per frame.
    /// </summary>
    public sealed class TargetLock
    {
        private const float DefaultMaxDistance = 0.12f;
        private const long DefaultGraceMs = 600;

        /// <summary>Overlap at which two boxes of one class are taken to be the same object.</summary>
        public const float SameObjectIou = 0.3f;

        /// <summary>How far the smoothed box moves towards each new detection.</summary>
        private const float Smoothing = 0.5f;

        private readonly float _maxDistance;
        private readonly long _graceMs;
        private long _lastSeenMs;
        private long _lockedAtMs;
        private long _lastUpdateMs; // Clear has no clock of its own.

        public TargetLock(float maxDistance = DefaultMaxDistance, long graceMs = DefaultGraceMs)
        {
            _maxDistance = maxDistance;
            _graceMs = graceMs;
        }

        public bool HasTarget { get; private set; }

        /// <summary>Changes whenever the lock moves to a different object, so a scan in progress can be reset.</summary>
        public int LockId { get; private set; }

        /// <summary>The locked box, smoothed. Default when there is no target.</summary>
        public Detection Target { get; private set; }

        /// <summary>What the last <see cref="Update"/> or <see cref="Clear"/> did, and why.</summary>
        public LockStep Last { get; private set; }

        public void Update(IReadOnlyList<Detection> detections, float reticleX, float reticleY, long nowMs)
        {
            _lastUpdateMs = nowMs;
            LockStep step = Survey(detections);

            int same = FindSame(detections, reticleX, reticleY);
            if (same >= 0)
            {
                Detection seen = detections[same];
                step.Change = LockChange.Kept;
                step.MovedBy = (float)TargetPicker.Distance(seen, Target.X, Target.Y);
                step.ResizedBy = Target.Area > 0f ? Math.Abs(seen.Area - Target.Area) / Target.Area : 0f;
                step.HeldMs = HeldMs(nowMs);
                Target = Smooth(Target, seen);
                _lastSeenMs = nowMs;
                Last = step;
                return;
            }

            int pick = TargetPicker.Pick(detections, reticleX, reticleY, _maxDistance);
            if (pick >= 0)
            {
                step.Change = HasTarget ? LockChange.Switched : LockChange.Acquired;
                if (HasTarget) step.Reason = WhySwitched(detections, reticleX, reticleY);
                Target = detections[pick];
                HasTarget = true;
                LockId++;
                _lastSeenMs = nowMs;
                _lockedAtMs = nowMs;
                Last = step;
                return;
            }

            if (!HasTarget)
            {
                Last = step;
                return;
            }

            step.Reason = LockReason.NoBoxNearAim;
            step.HeldMs = HeldMs(nowMs);

            // A clock set backwards restarts the grace period rather than stretching it.
            if (nowMs < _lastSeenMs) _lastSeenMs = nowMs;
            if (nowMs - _lastSeenMs >= _graceMs)
            {
                step.Change = LockChange.Lost;
                step.Reason = LockReason.GraceExpired;
                Drop();
            }

            Last = step;
        }

        public void Clear()
        {
            Last = HasTarget
                ? new LockStep { Change = LockChange.Lost, Reason = LockReason.Cleared, HeldMs = HeldMs(_lastUpdateMs) }
                : default;
            Drop();
        }

        private void Drop()
        {
            HasTarget = false;
            Target = default;
            _lastSeenMs = 0;
        }

        // Never negative, even if the clock was set backwards.
        private long HeldMs(long nowMs) => Math.Max(0L, nowMs - _lockedAtMs);

        /// <summary>The counts and overlap of a new result against the target held before it.</summary>
        private LockStep Survey(IReadOnlyList<Detection> detections)
        {
            var step = new LockStep { Boxes = detections?.Count ?? 0 };
            if (!HasTarget) return step;

            for (int i = 0; i < step.Boxes; i++)
            {
                Detection d = detections[i];
                if (d.ClassId == Target.ClassId) step.SameClassBoxes++;
                step.BestIou = Math.Max(step.BestIou, Detection.Iou(Target, d));
            }

            return step;
        }

        /// <summary>Why the held target could not be continued. Call before the target is replaced.</summary>
        private LockReason WhySwitched(IReadOnlyList<Detection> detections, float reticleX, float reticleY)
        {
            float bestIou = 0f;
            bool otherClass = false;
            bool sameClassTooLow = false;

            for (int i = 0; i < detections.Count; i++)
            {
                Detection d = detections[i];
                float iou = Detection.Iou(Target, d);
                if (iou >= SameObjectIou && iou > bestIou)
                {
                    bestIou = iou;
                    otherClass = d.ClassId != Target.ClassId;
                }

                if (d.ClassId == Target.ClassId && iou < SameObjectIou && CanAimAt(d, reticleX, reticleY))
                    sameClassTooLow = true;
            }

            if (otherClass) return LockReason.ClassChanged;
            return sameClassTooLow ? LockReason.OverlapTooLow : LockReason.NoBoxNearAim;
        }

        private bool CanAimAt(Detection d, float reticleX, float reticleY) =>
            d.Contains(reticleX, reticleY) || TargetPicker.Distance(d, reticleX, reticleY) <= _maxDistance;

        /// <summary>The detection that best continues the current target and can still be aimed at, or -1.</summary>
        private int FindSame(IReadOnlyList<Detection> detections, float reticleX, float reticleY)
        {
            if (!HasTarget || detections == null) return -1;

            int best = -1;
            float bestIou = 0f;
            for (int i = 0; i < detections.Count; i++)
            {
                Detection d = detections[i];
                if (d.ClassId != Target.ClassId) continue;
                if (!CanAimAt(d, reticleX, reticleY)) continue;

                float iou = Detection.Iou(Target, d);
                if (iou >= SameObjectIou && iou > bestIou)
                {
                    best = i;
                    bestIou = iou;
                }
            }

            return best;
        }

        private static Detection Smooth(Detection from, Detection to)
        {
            to.X = Lerp(from.X, to.X);
            to.Y = Lerp(from.Y, to.Y);
            to.Width = Lerp(from.Width, to.Width);
            to.Height = Lerp(from.Height, to.Height);
            return to;
        }

        private static float Lerp(float a, float b) => a + (b - a) * Smoothing;
    }
}
