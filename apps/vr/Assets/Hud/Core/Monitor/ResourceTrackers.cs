using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Averages a load over the last few seconds, so that one busy moment is not "high".</summary>
    internal sealed class LoadWindow
    {
        private const long WindowMs = 5000;
        /// <summary>Five samples a second apart span four seconds; the rest allows for uneven frames.</summary>
        private const long FullMs = 3500;

        private readonly Queue<KeyValuePair<long, float>> _samples = new Queue<KeyValuePair<long, float>>();

        /// <summary>
        /// Whether the average covers its time. It does not just after a start or a sleep, when it may
        /// rest on a single busy sample.
        /// </summary>
        public bool IsFull { get; private set; }

        public void Clear()
        {
            _samples.Clear();
            IsFull = false;
        }

        public double Add(long utcMs, float value)
        {
            _samples.Enqueue(new KeyValuePair<long, float>(utcMs, value));
            while (utcMs - _samples.Peek().Key >= WindowMs)
            {
                _samples.Dequeue();
            }

            IsFull = utcMs - _samples.Peek().Key >= FullMs;

            double sum = 0;
            foreach (var sample in _samples)
            {
                sum += sample.Value;
            }

            return sum / _samples.Count;
        }
    }

    /// <summary>Turns a byte counter that only grows into bytes per second.</summary>
    internal sealed class RateCounter
    {
        /// <summary>A longer silence is sleep, and an average across it would mean nothing.</summary>
        private const long MaxGapMs = 5000;

        private long? _bytes;
        private long _utcMs;

        /// <summary>Null when there is no usable earlier count to compare with.</summary>
        public float? Add(long utcMs, long? bytes)
        {
            if (bytes < 0)
            {
                bytes = null;
            }

            long? before = _bytes;
            long elapsedMs = utcMs - _utcMs;
            _bytes = bytes;
            _utcMs = utcMs;

            if (!bytes.HasValue || !before.HasValue || bytes.Value < before.Value
                || elapsedMs <= 0 || elapsedMs > MaxGapMs)
            {
                return null;
            }

            return (float)((bytes.Value - before.Value) / (elapsedMs / 1000.0));
        }
    }
}
