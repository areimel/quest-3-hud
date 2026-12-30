using System.Collections.Generic;

namespace Hud.Core
{
    public enum ResourceLevel { Unknown, Normal, High }

    /// <summary>One line of the resource feed.</summary>
    public sealed class ResourceReading
    {
        /// <summary>An id from <see cref="ResourceCatalog"/>.</summary>
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        /// <summary>"percent", "gigabytes", "celsius" or "bytesPerSecond".</summary>
        public string Unit { get; set; } = "";
        /// <summary>In <see cref="Unit"/>. Null, and left out of the JSON, when the device did not say.</summary>
        public float? Value { get; set; }
        /// <summary>The most <see cref="Value"/> can be, where there is such a thing.</summary>
        public float? Max { get; set; }
        /// <summary>How full a gauge should be, 0 to 1. Null for a reading with no natural maximum.</summary>
        public float? Fraction { get; set; }
        public ResourceLevel Level { get; set; }
        /// <summary>
        /// The last minute, oldest first, one point a second, each 0 to 1. Points are fractions, or
        /// shares of the highest point for a reading with no maximum. A null point is a gap.
        /// </summary>
        public List<float?> History { get; set; } = new List<float?>();
    }

    /// <summary>
    /// The resource feed: everything a skin needs to draw the headset's state. Written with
    /// <see cref="HudJson"/> it is the JSON feed described in docs/resource-feed.md.
    /// </summary>
    public sealed class ResourceSnapshot
    {
        public const int CurrentVersion = 1;
        /// <summary>The most points a history holds, one a second.</summary>
        public const int HistorySeconds = 60;

        public int Version { get; set; } = CurrentVersion;
        /// <summary>When the readings were taken. 0 before the first.</summary>
        public long AtUtcMs { get; set; }
        /// <summary>Every reading of <see cref="ResourceCatalog"/>, in its order.</summary>
        public List<ResourceReading> Readings { get; set; } = new List<ResourceReading>();

        /// <summary>The reading with this id, or null.</summary>
        public ResourceReading Find(string id)
        {
            // A loop, because a lambda would allocate for every reading every second.
            for (int i = 0; i < Readings.Count; i++)
            {
                if (Readings[i].Id == id)
                {
                    return Readings[i];
                }
            }

            return null;
        }
    }
}
