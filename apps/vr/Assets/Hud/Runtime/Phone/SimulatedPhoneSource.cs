using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// A pretend phone for tests and for running without one. It is not paired and says nothing until
    /// <see cref="Connect"/>; then it sends what was subscribed to once a second.
    /// </summary>
    public sealed class SimulatedPhoneSource : IPhoneSource
    {
        const long IntervalMs = 1000;
        const long HourMs = 60 * 60 * 1000;

        readonly Queue<PhoneMessage> queue = new Queue<PhoneMessage>();
        long sentAtMs;

        public PhoneLinkState State { get; set; } = PhoneLinkState.NotPaired;
        public int Session { get; private set; }
        /// <summary>What it sends. Changes show from the next message on.</summary>
        public PhoneSnapshot Data { get; set; } = Example();
        /// <summary>The last subscription of this session, or null.</summary>
        public PhoneWants Wants { get; private set; }
        /// <summary>How many subscriptions it has taken, over all sessions.</summary>
        public int Subscriptions { get; private set; }

        /// <summary>Made-up readings: the coordinates are nobody's.</summary>
        public static PhoneSnapshot Example()
        {
            return new PhoneSnapshot
            {
                Location = new PhoneLocation { Lat = 10.0, Lon = 20.0, AccuracyM = 8, AltitudeM = 35, SpeedMps = 0 },
                Heading = new PhoneHeading { MagneticDeg = 88, TrueDeg = 90, Accuracy = PhoneCompassAccuracy.High },
                Steps = new PhoneSteps { Today = 4210, SinceMs = HudTime.Now.UtcMs - 3 * HourMs },
                Battery = new PhoneBattery { Percent = 72, Charging = false },
                Signal = new PhoneSignal { Network = PhoneNetwork.Cell, Generation = "5g", Bars = 3 },
            };
        }

        public void Connect()
        {
            State = PhoneLinkState.Connected;
            Session++;
            Wants = null;
            queue.Clear();
        }

        public void Drop()
        {
            State = PhoneLinkState.Offline;
            queue.Clear();
        }

        /// <summary>Like the real phone, sends the compass reading first, wanted or not.</summary>
        public void PressAlign()
        {
            if (Data != null && Data.Heading != null)
                queue.Enqueue(new PhoneMessage
                {
                    Data = new PhoneSnapshot { AtMs = HudTime.Now.UtcMs, Heading = Copy(Data.Heading) }
                });
            queue.Enqueue(new PhoneMessage { Align = true });
        }

        public bool Subscribe(PhoneWants wants)
        {
            if (State != PhoneLinkState.Connected) return false;
            Wants = wants;
            Subscriptions++;
            sentAtMs = 0;       // the first message goes at once
            return true;
        }

        public bool TryReceive(out PhoneMessage next)
        {
            QueueDue();
            if (queue.Count == 0)
            {
                next = default(PhoneMessage);
                return false;
            }
            next = queue.Dequeue();
            return true;
        }

        public void Dispose() { queue.Clear(); }

        void QueueDue()
        {
            if (State != PhoneLinkState.Connected || Wants == null || Wants.Groups.Count == 0 || Data == null) return;
            long now = HudTime.Now.UtcMs;
            // A clock set back sends at once rather than waiting for it to catch up.
            if (now >= sentAtMs && now - sentAtMs < IntervalMs) return;
            sentAtMs = now;

            // New objects every time, because the receiver keeps what it is given.
            var message = new PhoneSnapshot { AtMs = now };
            foreach (var group in Wants.Groups)
            {
                if (group == PhoneGroups.Location) message.Location = Copy(Data.Location, now);
                else if (group == PhoneGroups.Heading) message.Heading = Copy(Data.Heading);
                else if (group == PhoneGroups.Steps) message.Steps = Copy(Data.Steps);
                else if (group == PhoneGroups.Battery) message.Battery = Copy(Data.Battery);
                else if (group == PhoneGroups.Signal) message.Signal = Copy(Data.Signal);
            }
            queue.Enqueue(new PhoneMessage { Data = message });
        }

        static PhoneLocation Copy(PhoneLocation from, long fixMs)
        {
            return from == null ? null : new PhoneLocation
            {
                Lat = from.Lat, Lon = from.Lon, AccuracyM = from.AccuracyM, AltitudeM = from.AltitudeM,
                SpeedMps = from.SpeedMps, CourseDeg = from.CourseDeg, FixMs = fixMs
            };
        }

        static PhoneHeading Copy(PhoneHeading from)
        {
            return from == null ? null : new PhoneHeading
            {
                MagneticDeg = from.MagneticDeg, TrueDeg = from.TrueDeg, Accuracy = from.Accuracy
            };
        }

        static PhoneSteps Copy(PhoneSteps from)
        {
            return from == null ? null : new PhoneSteps { Today = from.Today, SinceMs = from.SinceMs };
        }

        static PhoneBattery Copy(PhoneBattery from)
        {
            return from == null ? null : new PhoneBattery { Percent = from.Percent, Charging = from.Charging };
        }

        static PhoneSignal Copy(PhoneSignal from)
        {
            return from == null ? null : new PhoneSignal
            {
                Network = from.Network, Generation = from.Generation, Bars = from.Bars
            };
        }
    }
}
