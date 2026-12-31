using System;
using System.Collections.Generic;

namespace Hud.Core
{
    public enum NorthSource { None, ByHand, Aligned, Walking }

    /// <summary>
    /// Where north is in the headset's yaw, learnt from the phone: its compass on request (Align), or
    /// the course of travel while walking, assuming the wearer mostly looks ahead.
    /// </summary>
    public sealed class NorthCorrection
    {
        private const double SlowestWalkMps = 1.0;
        private const double FastestRunMps = 4.0;
        private const double WorstAccuracyM = 20;
        private const long OldestFixMs = 5000;
        private const long LongestGapMs = 10000;
        private const int WindowSize = 8;
        private const float AgreementDegrees = 20f;
        private const float SidewaysDegrees = 45f;
        private const float NudgeShare = 0.05f;
        private const float LargestNudgeDegrees = 1f;

        private readonly List<float> _samples = new List<float>(WindowSize + 1);
        private float? _north;
        private NorthSource _phoneSource;
        private bool _handWins;
        private bool _everByHand;
        private long _sampleMs;
        private long? _lastFix;

        public NorthCorrection(bool setByHand)
        {
            _handWins = setByHand;
            _everByHand = setByHand;
        }

        /// <summary>Drops the phone's north; walking does not correct again until the next Align.</summary>
        public void SetByHand()
        {
            _north = null;
            _handWins = true;
            _everByHand = true;
            _samples.Clear();
        }

        /// <summary>Drops what a forgotten phone taught; a north set by hand stays as it was.</summary>
        public void ForgetPhone()
        {
            _north = null;
            _samples.Clear();
            _lastFix = null;
        }

        /// <summary>False without a bearing.</summary>
        public bool Align(float headYaw, PhoneHeading heading)
        {
            double? bearing = heading == null ? null : heading.BearingDeg;
            if (!bearing.HasValue) return false;

            _north = HeadingMath.Normalize360(headYaw - (float)bearing.Value);
            _phoneSource = NorthSource.Aligned;
            _handWins = false;
            _samples.Clear();
            return true;
        }

        /// <summary>One location reading while walking. True if north moved.</summary>
        public bool AddFix(float headYaw, PhoneLocation fix, long nowMs)
        {
            if (_handWins || !IsWalking(fix, nowMs)) return false;

            // The same fix is sent again every second until there is a new one.
            long id = fix.FixMs ?? fix.FixUtcMs;
            if (id == _lastFix) return false;
            _lastFix = id;

            if (_samples.Count > 0 && (nowMs < _sampleMs || nowMs - _sampleMs > LongestGapMs)) _samples.Clear();
            _sampleMs = nowMs;
            float sample = HeadingMath.Normalize360(headYaw - (float)fix.CourseDeg.Value);
            _samples.Add(sample);
            if (_samples.Count > WindowSize) _samples.RemoveAt(0);

            float mean;
            bool agreed = Agreed(out mean);
            if (!_north.HasValue)
            {
                if (!agreed) return false;
                _north = mean;
                _phoneSource = NorthSource.Walking;
                return true;
            }

            float error = HeadingMath.DeltaDegrees(_north.Value, sample);
            if (Math.Abs(error) <= SidewaysDegrees)
            {
                float step = Math.Max(-LargestNudgeDegrees, Math.Min(LargestNudgeDegrees, error * NudgeShare));
                _north = HeadingMath.Normalize360(_north.Value + step);
                return step != 0f;
            }

            // A long, steady disagreement with a north learnt by walking: the tracking was reset.
            if (_phoneSource != NorthSource.Walking || !agreed
                || Math.Abs(HeadingMath.DeltaDegrees(_north.Value, mean)) <= SidewaysDegrees)
            {
                return false;
            }

            _north = mean;
            return true;
        }

        public NorthSource Source(bool usePhone)
        {
            if (usePhone && _north.HasValue) return _phoneSource;
            return _everByHand ? NorthSource.ByHand : NorthSource.None;
        }

        public float NorthYaw(float byHandYaw, bool usePhone)
        {
            return usePhone && _north.HasValue ? _north.Value : byHandYaw;
        }

        private static bool IsWalking(PhoneLocation fix, long nowMs)
        {
            return fix != null && fix.CourseDeg.HasValue
                && fix.SpeedMps >= SlowestWalkMps && fix.SpeedMps <= FastestRunMps
                && fix.AccuracyM <= WorstAccuracyM && nowMs - fix.FixUtcMs <= OldestFixMs;
        }

        /// <summary>A full window, all close to its circular mean.</summary>
        private bool Agreed(out float mean)
        {
            double sin = 0, cos = 0;
            foreach (var sample in _samples)
            {
                double radians = sample * Math.PI / 180.0;
                sin += Math.Sin(radians);
                cos += Math.Cos(radians);
            }

            mean = HeadingMath.Normalize360((float)(Math.Atan2(sin, cos) * 180.0 / Math.PI));
            if (_samples.Count < WindowSize) return false;

            foreach (var sample in _samples)
            {
                if (Math.Abs(HeadingMath.DeltaDegrees(mean, sample)) > AgreementDegrees) return false;
            }

            return true;
        }
    }
}
