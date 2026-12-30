using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>What one reading of the resource feed is, and when it counts as high.</summary>
    public sealed class ResourceDefinition
    {
        public ResourceDefinition(string id, string label, string unit, float? highAt, float? clearsAt)
        {
            Id = id;
            Label = label;
            Unit = unit;
            HighAt = highAt;
            ClearsAt = clearsAt;
        }

        public string Id { get; }
        public string Label { get; }
        public string Unit { get; }
        /// <summary>
        /// High from here up: degrees for temperature, percent of the maximum for the others.
        /// Null for a reading that is never high.
        /// </summary>
        public float? HighAt { get; }
        /// <summary>A high reading stays high until it drops below this, so it does not flicker.</summary>
        public float? ClearsAt { get; }
    }

    /// <summary>The single list of readings, in their default order.</summary>
    public static class ResourceCatalog
    {
        public const string Cpu = "cpu";
        public const string Gpu = "gpu";
        public const string Ram = "ram";
        public const string Temperature = "temperature";
        public const string Storage = "storage";
        public const string Download = "download";
        public const string Upload = "upload";

        public const string Percent = "percent";
        public const string Gigabytes = "gigabytes";
        public const string Celsius = "celsius";
        public const string BytesPerSecond = "bytesPerSecond";

        public static IReadOnlyList<ResourceDefinition> All { get; } = new[]
        {
            new ResourceDefinition(Cpu, "CPU", Percent, 90f, 85f),
            new ResourceDefinition(Gpu, "GPU", Percent, 90f, 85f),
            new ResourceDefinition(Ram, "RAM", Gigabytes, 90f, 85f),
            new ResourceDefinition(Temperature, "Temp", Celsius, 45f, 42f),
            new ResourceDefinition(Storage, "Storage", Gigabytes, 90f, 85f),
            new ResourceDefinition(Download, "Down", BytesPerSecond, null, null),
            new ResourceDefinition(Upload, "Up", BytesPerSecond, null, null)
        };

        public static IReadOnlyList<string> Ids { get; } = new[]
        {
            Cpu, Gpu, Ram, Temperature, Storage, Download, Upload
        };

        /// <summary>The definition with this id, or null.</summary>
        public static ResourceDefinition Find(string id)
        {
            foreach (var definition in All)
            {
                if (definition.Id == id)
                {
                    return definition;
                }
            }

            return null;
        }
    }
}
