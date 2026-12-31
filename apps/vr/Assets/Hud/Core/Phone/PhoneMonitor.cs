using System;

namespace Hud.Core
{
    /// <summary>The latest reading of each group, dropped when no newer one arrives in time.</summary>
    public sealed class PhoneMonitor
    {
        /// <summary>The contract's <c>sensorStaleAfterMs</c>.</summary>
        public const long StaleAfterMs = 5000;

        /// <summary>The contract's <c>slowLocationIntervalMs</c>.</summary>
        public const long SlowLocationIntervalMs = 300000;

        /// <summary>Past this age a fix is not where the phone is now: two slow fixes were missed.</summary>
        private const long OldFixAfterMs = 3 * SlowLocationIntervalMs;

        // When each held group arrived, on the headset clock.
        private long _locationMs, _headingMs, _stepsMs, _batteryMs, _signalMs;

        // The last position that came without a fix time, kept also after it went stale.
        private PhoneLocation _untimed;

        public PhoneMonitor()
        {
            Latest = new PhoneSnapshot();
        }

        /// <summary>Never null. A new object after every change.</summary>
        public PhoneSnapshot Latest { get; private set; }

        /// <summary>For anything that would show or use a position as the current one.</summary>
        public static bool IsFixOld(PhoneLocation fix, long nowMs)
        {
            return fix != null && nowMs - fix.FixUtcMs > OldFixAfterMs;
        }

        /// <summary>A group present replaces that whole group.</summary>
        /// <param name="nowMs">When the message was received, on the headset clock.</param>
        public void Add(PhoneSnapshot message, long nowMs)
        {
            if (message == null) return;
            var next = Copy(Latest);
            next.AtMs = message.AtMs;

            var location = message.Location;
            if (location != null)
            {
                location.FixUtcMs = FixTime(location, message.AtMs, nowMs);
                next.Location = location;
                _locationMs = nowMs;
            }

            if (message.Heading != null) { next.Heading = message.Heading; _headingMs = nowMs; }
            if (message.Steps != null) { next.Steps = message.Steps; _stepsMs = nowMs; }
            if (message.Battery != null) { next.Battery = message.Battery; _batteryMs = nowMs; }
            if (message.Signal != null) { next.Signal = message.Signal; _signalMs = nowMs; }
            Latest = next;
        }

        /// <summary>Drops groups older than <see cref="StaleAfterMs"/>.</summary>
        public void Tick(long nowMs)
        {
            bool location = Expired(Latest.Location, ref _locationMs, nowMs);
            bool heading = Expired(Latest.Heading, ref _headingMs, nowMs);
            bool steps = Expired(Latest.Steps, ref _stepsMs, nowMs);
            bool battery = Expired(Latest.Battery, ref _batteryMs, nowMs);
            bool signal = Expired(Latest.Signal, ref _signalMs, nowMs);
            if (!(location || heading || steps || battery || signal)) return;

            var next = Copy(Latest);
            if (location) next.Location = null;
            if (heading) next.Heading = null;
            if (steps) next.Steps = null;
            if (battery) next.Battery = null;
            if (signal) next.Signal = null;
            Latest = next;
        }

        public void Clear()
        {
            _untimed = null;
            var held = Latest;
            if (held.AtMs == 0 && held.Location == null && held.Heading == null && held.Steps == null
                && held.Battery == null && held.Signal == null)
            {
                return;
            }

            Latest = new PhoneSnapshot();
        }

        private long FixTime(PhoneLocation location, long atMs, long nowMs)
        {
            if (location.FixMs.HasValue) return nowMs - Math.Max(0L, atMs - location.FixMs.Value);
            if (!location.HasPosition) return nowMs;

            // Without a fix time, the same position again is taken as the same fix.
            bool repeated = _untimed != null && _untimed.Lat == location.Lat && _untimed.Lon == location.Lon;
            long time = repeated ? Math.Min(_untimed.FixUtcMs, nowMs) : nowMs;
            _untimed = location;    // the caller puts the time on it
            return time;
        }

        private static bool Expired(object group, ref long arrivedMs, long nowMs)
        {
            if (group == null) return false;
            // The clock was set back: count from now, so the group cannot stay for hours.
            if (nowMs < arrivedMs) arrivedMs = nowMs;
            return nowMs - arrivedMs >= StaleAfterMs;
        }

        private static PhoneSnapshot Copy(PhoneSnapshot from)
        {
            return new PhoneSnapshot
            {
                AtMs = from.AtMs,
                Location = from.Location,
                Heading = from.Heading,
                Steps = from.Steps,
                Battery = from.Battery,
                Signal = from.Signal
            };
        }
    }
}
