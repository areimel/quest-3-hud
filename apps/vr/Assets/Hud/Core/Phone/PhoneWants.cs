using System;
using System.Collections.Generic;
using System.Linq;

namespace Hud.Core
{
    /// <summary>What <c>sensors.sub</c> asks for, worked out from the widgets on show.</summary>
    public sealed class PhoneWants
    {
        private PhoneWants(IReadOnlyList<string> groups, bool slow)
        {
            Groups = groups;
            Slow = slow;
        }

        /// <summary>Each once, in the order of <see cref="PhoneGroups.All"/>.</summary>
        public IReadOnlyList<string> Groups { get; }

        /// <summary>True when only the weather needs the location, which then may come rarely.</summary>
        public bool Slow { get; }

        public static PhoneWants For(IEnumerable<string> widgetIds, bool usePhoneLocation, bool usePhoneNorth)
        {
            var wanted = new HashSet<string>();
            bool live = false;
            bool weather = false;
            foreach (var id in widgetIds ?? Array.Empty<string>())
            {
                switch (id == null ? "" : id.ToLowerInvariant())
                {
                    case "location":
                        live = true;
                        break;
                    case "motion":
                        live = true;
                        wanted.Add(PhoneGroups.Steps);
                        break;
                    case "phone":
                        wanted.Add(PhoneGroups.Battery);
                        wanted.Add(PhoneGroups.Signal);
                        break;
                    case "heading":
                        if (!usePhoneNorth) break;
                        live = true;
                        wanted.Add(PhoneGroups.Heading);
                        break;
                    case "weather":
                        weather |= usePhoneLocation;
                        break;
                }
            }

            if (live || weather) wanted.Add(PhoneGroups.Location);
            return new PhoneWants(PhoneGroups.All.Where(wanted.Contains).ToArray(), weather && !live);
        }

        public bool Same(PhoneWants other)
        {
            return other != null && Slow == other.Slow && Groups.SequenceEqual(other.Groups);
        }
    }
}
