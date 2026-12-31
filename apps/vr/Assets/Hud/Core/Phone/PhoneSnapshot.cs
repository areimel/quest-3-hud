using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The wire names of the sensor groups.</summary>
    public static class PhoneGroups
    {
        public const string Location = "location", Heading = "heading", Steps = "steps",
            Battery = "battery", Signal = "signal";

        private static readonly IReadOnlyList<string> Names =
            Array.AsReadOnly(new[] { Location, Heading, Steps, Battery, Signal });

        public static IReadOnlyList<string> All { get { return Names; } }
    }

    public enum PhoneCompassAccuracy { Low, Medium, High }

    public enum PhoneNetwork { None, Wifi, Cell }

    // Null = the phone did not say. Objects are never changed once in a snapshot (except FixUtcMs).

    public sealed class PhoneLocation
    {
        public double? Lat { get; set; }
        public double? Lon { get; set; }
        public double? AccuracyM { get; set; }
        public double? AltitudeM { get; set; }
        public double? SpeedMps { get; set; }
        public double? CourseDeg { get; set; }
        /// <summary>The fix's time on the phone clock.</summary>
        public long? FixMs { get; set; }
        /// <summary>The fix's time on the headset clock; set by <see cref="PhoneMonitor.Add"/>.</summary>
        public long FixUtcMs { get; set; }

        public bool HasPosition { get { return Lat.HasValue && Lon.HasValue; } }
    }

    public sealed class PhoneHeading
    {
        public double? MagneticDeg { get; set; }
        public double? TrueDeg { get; set; }
        public PhoneCompassAccuracy? Accuracy { get; set; }

        /// <summary>True north where the phone knows it, else magnetic.</summary>
        public double? BearingDeg { get { return TrueDeg ?? MagneticDeg; } }
    }

    public sealed class PhoneSteps
    {
        public long? Today { get; set; }
        /// <summary>Phone clock when today's count began.</summary>
        public long? SinceMs { get; set; }
    }

    public sealed class PhoneBattery
    {
        public int? Percent { get; set; }
        public bool? Charging { get; set; }
    }

    public sealed class PhoneSignal
    {
        public PhoneNetwork? Network { get; set; }
        /// <summary>"2g" to "5g", only on a cell network.</summary>
        public string Generation { get; set; }
        public int? Bars { get; set; }
    }

    /// <summary>One message, and also the merged latest readings. A null group is no such reading.</summary>
    public sealed class PhoneSnapshot
    {
        public const int CurrentVersion = 1;

        /// <summary>Phone clock.</summary>
        public long AtMs { get; set; }
        public PhoneLocation Location { get; set; }
        public PhoneHeading Heading { get; set; }
        public PhoneSteps Steps { get; set; }
        public PhoneBattery Battery { get; set; }
        public PhoneSignal Signal { get; set; }
    }
}
