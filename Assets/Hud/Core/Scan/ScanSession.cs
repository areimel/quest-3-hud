using System;

namespace Hud.Core
{
    public enum ScanPhase
    {
        Searching,
        Locked,
        Scanning,
        Complete
    }

    /// <summary>
    /// The hold-to-scan state machine. All time comes in as wall-clock milliseconds; the system clock
    /// is never read here.
    /// </summary>
    public sealed class ScanSession
    {
        private readonly long _durationMs;
        private long _startMs;
        private bool _wasHeld;

        public ScanSession(long scanDurationMs)
        {
            _durationMs = Math.Max(1, scanDurationMs);
        }

        public ScanPhase Phase { get; private set; }

        /// <summary>0..1; 1 once the scan is complete.</summary>
        public float Progress { get; private set; }

        public void Tick(bool hasTarget, bool triggerHeld, long nowMs)
        {
            bool pressed = triggerHeld && !_wasHeld;
            _wasHeld = triggerHeld;

            switch (Phase)
            {
                case ScanPhase.Searching:
                    // A press on this same tick does not count: the trigger was held as the target locked.
                    if (hasTarget) Phase = ScanPhase.Locked;
                    break;

                case ScanPhase.Locked:
                    if (!hasTarget) Phase = ScanPhase.Searching;
                    else if (pressed)
                    {
                        Phase = ScanPhase.Scanning;
                        _startMs = nowMs;
                    }
                    break;

                case ScanPhase.Scanning:
                    if (!hasTarget) Stop(ScanPhase.Searching);
                    else if (!triggerHeld) Stop(ScanPhase.Locked);
                    else Advance(nowMs);
                    break;
            }
        }

        /// <summary>
        /// Goes back to Searching from any phase. A trigger still held must be released before it
        /// can start another scan.
        /// </summary>
        public void Dismiss()
        {
            Stop(ScanPhase.Searching);
            _wasHeld = true;
        }

        private void Stop(ScanPhase next)
        {
            Phase = next;
            Progress = 0f;
        }

        private void Advance(long nowMs)
        {
            // A clock set backwards starts the hold again instead of going negative.
            if (nowMs < _startMs) _startMs = nowMs;

            Progress = (float)Math.Min(1.0, (nowMs - _startMs) / (double)_durationMs);
            if (nowMs - _startMs >= _durationMs)
            {
                Progress = 1f;
                Phase = ScanPhase.Complete;
            }
        }
    }
}
