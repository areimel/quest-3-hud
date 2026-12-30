using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// The PC's clock against the headset's, from the last few pings: the quickest round trip tells it
    /// best (protocol 7.2).
    /// </summary>
    public sealed class LinkClock
    {
        public const int Samples = 5;
        /// <summary>A smaller change than this is noise.</summary>
        public const long ToleranceMs = 100;

        struct Sample
        {
            public long RoundTripMs, OffsetMs;
        }

        readonly Queue<Sample> last = new Queue<Sample>();

        public bool Measured { get { return last.Count == Samples; } }

        /// <param name="sentMs">The headset's clock when the ping went out.</param>
        /// <param name="receivedMs">The headset's clock when the pong came in.</param>
        public void Add(long sentMs, long receivedMs, long pcMs)
        {
            if (receivedMs < sentMs) return;    // the headset's clock was set back in between
            if (last.Count == Samples) last.Dequeue();
            last.Enqueue(new Sample
            {
                RoundTripMs = receivedMs - sentMs,
                OffsetMs = (long)Math.Round(pcMs - (sentMs + receivedMs) / 2.0)
            });
        }

        /// <summary>PC time minus headset time; 0 before the first sample.</summary>
        public long OffsetMs
        {
            get
            {
                long best = long.MaxValue, offset = 0;
                foreach (Sample sample in last)
                {
                    if (sample.RoundTripMs >= best) continue;
                    best = sample.RoundTripMs;
                    offset = sample.OffsetMs;
                }
                return offset;
            }
        }
    }
}
