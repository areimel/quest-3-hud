using System;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// Reads a <c>sensors.data</c> message (protocol section 12). One bad field drops the whole message.
    /// Unknown groups and fields are ignored.
    /// </summary>
    public static class PhoneSensorReader
    {
        // In the order of the enums.
        private static readonly string[] Accuracies = { "low", "medium", "high" };
        private static readonly string[] Networks = { "none", "wifi", "cell" };
        private static readonly string[] Generations = { "2g", "3g", "4g", "5g" };

        /// <summary>False = drop the message, keep the link.</summary>
        public static bool TryRead(JObject message, out PhoneSnapshot snapshot)
        {
            snapshot = null;
            if (message == null) return false;

            var check = new BodyCheck();
            check.Integer(message, "v", "v", PhoneSnapshot.CurrentVersion, PhoneSnapshot.CurrentVersion);
            var read = new PhoneSnapshot { AtMs = check.Integer(message, "atMs", "atMs", 0, long.MaxValue) };

            JObject group = Group(check, message, PhoneGroups.Location);
            if (group != null) read.Location = Location(check, group);
            group = Group(check, message, PhoneGroups.Heading);
            if (group != null) read.Heading = Heading(check, group);
            group = Group(check, message, PhoneGroups.Steps);
            if (group != null) read.Steps = Steps(check, group);
            group = Group(check, message, PhoneGroups.Battery);
            if (group != null) read.Battery = Battery(check, group);
            group = Group(check, message, PhoneGroups.Signal);
            if (group != null) read.Signal = Signal(check, group);

            if (check.Code != null) return false;
            snapshot = read;
            return true;
        }

        private static JObject Group(BodyCheck check, JObject message, string name)
        {
            JToken token = BodyCheck.Get(message, name);
            return token == null ? null : check.Child(token, name);
        }

        private static PhoneLocation Location(BodyCheck check, JObject group)
        {
            var location = new PhoneLocation
            {
                Lat = Number(check, group, "lat", -90, 90),
                Lon = Number(check, group, "lon", -180, 180),
                AccuracyM = Number(check, group, "accuracyM", 0, 100000),
                AltitudeM = Number(check, group, "altitudeM", -1000, 20000),
                SpeedMps = Number(check, group, "speedMps", 0, 500),
                CourseDeg = Number(check, group, "courseDeg", 0, 360),
                FixMs = Whole(check, group, "fixMs", 0, long.MaxValue)
            };
            if (location.Lat.HasValue != location.Lon.HasValue) check.Invalid("location", "half a position");
            return location;
        }

        private static PhoneHeading Heading(BodyCheck check, JObject group)
        {
            int accuracy = Choice(check, group, "accuracy", Accuracies);
            return new PhoneHeading
            {
                MagneticDeg = Number(check, group, "magneticDeg", 0, 360),
                TrueDeg = Number(check, group, "trueDeg", 0, 360),
                Accuracy = accuracy < 0 ? (PhoneCompassAccuracy?)null : (PhoneCompassAccuracy)accuracy
            };
        }

        private static PhoneSteps Steps(BodyCheck check, JObject group)
        {
            return new PhoneSteps
            {
                Today = Whole(check, group, "today", 0, 1000000),
                SinceMs = Whole(check, group, "sinceMs", 0, long.MaxValue)
            };
        }

        private static PhoneBattery Battery(BodyCheck check, JObject group)
        {
            return new PhoneBattery
            {
                Percent = (int?)Whole(check, group, "percent", 0, 100),
                Charging = BodyCheck.Get(group, "charging") == null
                    ? (bool?)null
                    : check.Bool(group, "charging", "charging")
            };
        }

        private static PhoneSignal Signal(BodyCheck check, JObject group)
        {
            int network = Choice(check, group, "network", Networks);
            var signal = new PhoneSignal
            {
                Network = network < 0 ? (PhoneNetwork?)null : (PhoneNetwork)network,
                Bars = (int?)Whole(check, group, "bars", 0, 4)
            };

            // Without a cell network the generation is not looked at, whatever it holds.
            if (signal.Network == PhoneNetwork.Cell)
            {
                int generation = Choice(check, group, "generation", Generations);
                if (generation >= 0) signal.Generation = Generations[generation];
            }

            return signal;
        }

        private static double? Number(BodyCheck check, JObject group, string name, double min, double max)
        {
            if (BodyCheck.Get(group, name) == null) return null;
            return check.Number(group, name, name, min, max);
        }

        private static long? Whole(BodyCheck check, JObject group, string name, long min, long max)
        {
            if (BodyCheck.Get(group, name) == null) return null;
            return check.Integer(group, name, name, min, max);
        }

        /// <summary>The index in <paramref name="values"/>, or -1 when absent or unknown.</summary>
        private static int Choice(BodyCheck check, JObject group, string name, string[] values)
        {
            JToken token = BodyCheck.Get(group, name);
            if (token == null) return -1;
            int index = Array.IndexOf(values, check.TextOf(token, name, int.MaxValue));
            if (index < 0) check.Invalid(name, "unknown value");
            return index;
        }
    }
}
