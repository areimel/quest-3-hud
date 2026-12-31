using System.Collections.Generic;
using Hud.Core;

namespace Hud.PlayTests
{
    /// <summary>
    /// A connected phone that says exactly what a test tells it to, for what the simulated phone cannot:
    /// an old fix, or chosen messages.
    /// </summary>
    sealed class ScriptedPhoneSource : IPhoneSource
    {
        const long IntervalMs = 500;

        readonly Queue<PhoneMessage> queue = new Queue<PhoneMessage>();
        long sentAtMs;

        public PhoneLinkState State { get { return PhoneLinkState.Connected; } }
        public int Session { get { return 1; } }

        /// <summary>Set to send a made-up position, this old, twice a second.</summary>
        public long? FixAgeMs { get; set; }

        public void Send(PhoneMessage message) { queue.Enqueue(message); }

        public bool Subscribe(PhoneWants wants) { return true; }

        public bool TryReceive(out PhoneMessage next)
        {
            long now = HudTime.Now.UtcMs;
            if (FixAgeMs.HasValue && (now < sentAtMs || now - sentAtMs >= IntervalMs))
            {
                sentAtMs = now;
                Send(new PhoneMessage
                {
                    Data = new PhoneSnapshot
                    {
                        AtMs = now,
                        Location = new PhoneLocation { Lat = 10, Lon = 20, AccuracyM = 8, FixMs = now - FixAgeMs.Value }
                    }
                });
            }

            if (queue.Count == 0)
            {
                next = default(PhoneMessage);
                return false;
            }
            next = queue.Dequeue();
            return true;
        }

        public void Dispose() { queue.Clear(); }
    }
}
