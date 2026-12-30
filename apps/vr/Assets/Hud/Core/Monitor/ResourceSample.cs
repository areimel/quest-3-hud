namespace Hud.Core
{
    /// <summary>
    /// What a resource source read from the device at one moment, in raw units. Null means the device
    /// did not say. <see cref="ResourceMonitor"/> turns a run of these into a <see cref="ResourceSnapshot"/>.
    /// </summary>
    public sealed class ResourceSample
    {
        /// <summary>Android's PowerManager.THERMAL_STATUS_SEVERE, from which the device slows itself down.</summary>
        public const int SevereThermalStatus = 3;

        /// <summary>Load of the whole device, 0 to 100.</summary>
        public float? CpuPercent { get; set; }
        public float? GpuPercent { get; set; }
        public long? RamUsedBytes { get; set; }
        public long? RamTotalBytes { get; set; }
        public long? StorageUsedBytes { get; set; }
        public long? StorageTotalBytes { get; set; }
        /// <summary>Counters that only grow until the device restarts.</summary>
        public long? ReceivedBytes { get; set; }
        public long? SentBytes { get; set; }
        public float? BatteryCelsius { get; set; }
        /// <summary>Android's thermal status, 0 (none) to 6 (shutdown).</summary>
        public int? ThermalStatus { get; set; }
    }
}
