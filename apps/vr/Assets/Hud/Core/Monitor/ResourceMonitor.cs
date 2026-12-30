using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// The one place raw samples become the resource feed: network speed from byte counters, a minute
    /// of history and a level for each reading.
    /// </summary>
    public sealed class ResourceMonitor
    {
        // "GB" means what the device's own specification prints: binary for memory, decimal for storage.
        private const double RamBytesPerGigabyte = 1024.0 * 1024.0 * 1024.0;
        private const double StorageBytesPerGigabyte = 1000000000.0;

        private const float CoolestCelsius = 20f;
        private const float HottestCelsius = 50f;

        /// <summary>Keeps idle network noise from filling a graph.</summary>
        private const float RatePeakFloor = 100000f;

        private readonly Dictionary<string, ResourceHistory> _histories = new Dictionary<string, ResourceHistory>();
        private readonly HashSet<string> _high = new HashSet<string>();
        private readonly LoadWindow _cpu = new LoadWindow();
        private readonly LoadWindow _gpu = new LoadWindow();
        private readonly RateCounter _received = new RateCounter();
        private readonly RateCounter _sent = new RateCounter();
        private long _lastUtcMs;

        public ResourceMonitor()
        {
            var snapshot = new ResourceSnapshot();
            foreach (var definition in ResourceCatalog.All)
            {
                _histories.Add(definition.Id, new ResourceHistory());
                snapshot.Readings.Add(Blank(definition));
            }

            Latest = snapshot;
        }

        /// <summary>Never null. A new object after every <see cref="Add"/>.</summary>
        public ResourceSnapshot Latest { get; private set; }

        public void Add(ResourceSample sample, long utcMs)
        {
            if (sample == null)
            {
                sample = new ResourceSample();
            }

            if (utcMs < _lastUtcMs)
            {
                Restart();
            }

            _lastUtcMs = utcMs;
            var snapshot = new ResourceSnapshot { AtUtcMs = utcMs };
            foreach (var definition in ResourceCatalog.All)
            {
                var reading = Blank(definition);
                bool isRate = definition.Unit == ResourceCatalog.BytesPerSecond;
                Fill(reading, definition, sample, utcMs);

                var history = _histories[definition.Id];
                history.Add(utcMs / 1000, isRate ? reading.Value : reading.Fraction);
                reading.History = isRate ? history.SharesOfPeak(RatePeakFloor) : history.Points();
                snapshot.Readings.Add(reading);
            }

            Latest = snapshot;
        }

        /// <summary>The clock was set back, so nothing remembered by time can be placed any more.</summary>
        private void Restart()
        {
            foreach (var history in _histories.Values)
            {
                history.Clear();
            }

            _cpu.Clear();
            _gpu.Clear();
        }

        private static ResourceReading Blank(ResourceDefinition definition)
        {
            return new ResourceReading { Id = definition.Id, Label = definition.Label, Unit = definition.Unit };
        }

        private void Fill(ResourceReading reading, ResourceDefinition definition, ResourceSample sample, long utcMs)
        {
            switch (definition.Id)
            {
                case ResourceCatalog.Cpu:
                    FillLoad(reading, definition, _cpu, sample.CpuPercent, utcMs);
                    break;
                case ResourceCatalog.Gpu:
                    FillLoad(reading, definition, _gpu, sample.GpuPercent, utcMs);
                    break;
                case ResourceCatalog.Ram:
                    FillSpace(reading, definition, sample.RamUsedBytes, sample.RamTotalBytes, RamBytesPerGigabyte);
                    break;
                case ResourceCatalog.Temperature:
                    FillTemperature(reading, definition, sample);
                    break;
                case ResourceCatalog.Storage:
                    FillSpace(reading, definition, sample.StorageUsedBytes, sample.StorageTotalBytes,
                        StorageBytesPerGigabyte);
                    break;
                case ResourceCatalog.Download:
                    FillRate(reading, _received.Add(utcMs, sample.ReceivedBytes));
                    break;
                case ResourceCatalog.Upload:
                    FillRate(reading, _sent.Add(utcMs, sample.SentBytes));
                    break;
            }
        }

        private void FillLoad(ResourceReading reading, ResourceDefinition definition, LoadWindow window,
            float? percent, long utcMs)
        {
            if (!IsUsable(percent))
            {
                window.Clear();
                _high.Remove(definition.Id);
                return;
            }

            float value = Math.Min(percent.Value, 100f);
            double average = window.Add(utcMs, value);
            reading.Value = value;
            reading.Max = 100f;
            reading.Fraction = value / 100f;
            reading.Level = Latch(definition.Id, window.IsFull && average >= definition.HighAt.Value,
                average < definition.ClearsAt.Value);
        }

        private void FillSpace(ResourceReading reading, ResourceDefinition definition, long? used, long? total,
            double bytesPerGigabyte)
        {
            if (!used.HasValue || used.Value < 0 || !total.HasValue || total.Value <= 0)
            {
                _high.Remove(definition.Id);
                return;
            }

            long bytes = Math.Min(used.Value, total.Value);
            double fraction = (double)bytes / total.Value;
            reading.Value = (float)(bytes / bytesPerGigabyte);
            reading.Max = (float)(total.Value / bytesPerGigabyte);
            reading.Fraction = (float)fraction;
            reading.Level = Latch(definition.Id, fraction >= definition.HighAt.Value / 100.0,
                fraction < definition.ClearsAt.Value / 100.0);
        }

        private void FillTemperature(ResourceReading reading, ResourceDefinition definition, ResourceSample sample)
        {
            bool severe = sample.ThermalStatus >= ResourceSample.SevereThermalStatus;
            float? celsius = IsUsable(sample.BatteryCelsius) ? sample.BatteryCelsius : null;
            if (!celsius.HasValue && !severe)
            {
                _high.Remove(definition.Id);
                return;
            }

            if (celsius.HasValue)
            {
                float span = (celsius.Value - CoolestCelsius) / (HottestCelsius - CoolestCelsius);
                reading.Value = celsius;
                reading.Fraction = Math.Max(0f, Math.Min(span, 1f));
            }

            reading.Level = Latch(definition.Id, severe || celsius >= definition.HighAt.Value,
                !severe && celsius < definition.ClearsAt.Value);
        }

        private static void FillRate(ResourceReading reading, float? bytesPerSecond)
        {
            reading.Value = bytesPerSecond;
            reading.Level = bytesPerSecond.HasValue ? ResourceLevel.Normal : ResourceLevel.Unknown;
        }

        /// <summary>The level of a known reading, remembering "high" between the two limits.</summary>
        private ResourceLevel Latch(string id, bool raises, bool clears)
        {
            if (raises)
            {
                _high.Add(id);
            }
            else if (clears)
            {
                _high.Remove(id);
            }

            return _high.Contains(id) ? ResourceLevel.High : ResourceLevel.Normal;
        }

        private static bool IsUsable(float? value)
        {
            // False for null and NaN as well as for negative values.
            return value >= 0f && !float.IsInfinity(value.Value);
        }
    }
}
