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

        public void Update(IReadOnlyList<Detection> detections, float reticleX, float reticleY, long nowMs)
        {
            int same = FindSame(detections, reticleX, reticleY);
            if (same >= 0)
            {
                Target = Smooth(Target, detections[same]);
                _lastSeenMs = nowMs;
                return;
            }

            int pick = TargetPicker.Pick(detections, reticleX, reticleY, _maxDistance);
            if (pick >= 0)
            {
                Target = detections[pick];
                HasTarget = true;
                LockId++;
                _lastSeenMs = nowMs;
                return;
            }

            if (!HasTarget) return;

            // A clock set backwards restarts the grace period rather than stretching it.
            if (nowMs < _lastSeenMs) _lastSeenMs = nowMs;
            if (nowMs - _lastSeenMs >= _graceMs) Clear();
        }

        public void Clear()
        {
            HasTarget = false;
            Target = default;
            _lastSeenMs = 0;
        }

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
                if (!d.Contains(reticleX, reticleY)
                    && TargetPicker.Distance(d, reticleX, reticleY) > _maxDistance) continue;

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
