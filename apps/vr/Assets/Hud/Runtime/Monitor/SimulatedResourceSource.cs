using System;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Believable readings for the editor and tests. Every value depends only on the time asked for,
    /// and none comes near a High limit.
    /// </summary>
    public sealed class SimulatedResourceSource : IResourceSource
    {
        const long Gigabyte = 1L << 30;

        public ResourceSample Read(long utcMs)
        {
            double s = utcMs / 1000.0;
            return new ResourceSample
            {
                CpuPercent = (float)(42 + 14 * Math.Sin(s / 13) + 6 * Math.Sin(s / 3.1)),
                GpuPercent = (float)(56 + 12 * Math.Sin(s / 17) + 5 * Math.Sin(s / 4.3)),
                RamTotalBytes = 8 * Gigabyte,
                RamUsedBytes = (long)((4.6 + 0.3 * Math.Sin(s / 29)) * Gigabyte),
                StorageTotalBytes = 128 * Gigabyte,
                StorageUsedBytes = 57 * Gigabyte,
                ReceivedBytes = Counter(s, 180000, 150000, 7),
                SentBytes = Counter(s, 40000, 30000, 11),
                BatteryCelsius = (float)(33 + 2 * Math.Sin(s / 120)),
                ThermalStatus = 0
            };
        }

        /// <summary>
        /// A byte counter whose speed is rate + swing * sin(s / period): the integral of that, so it
        /// only grows as long as the swing is smaller than the rate.
        /// </summary>
        static long Counter(double s, double rate, double swing, double period)
        {
            return (long)(rate * s - swing * period * Math.Cos(s / period));
        }

        public void Dispose() { }
    }
}
