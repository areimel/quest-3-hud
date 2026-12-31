using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Ids of the visor modes.</summary>
    public static class VisorModeIds
    {
        public const string Standard = "standard";
        public const string Scan = "scan";
        /// <summary>No mode with this id is registered yet.</summary>
        public const string Highlight = "highlight";
        /// <summary>No mode with this id is registered yet.</summary>
        public const string Thermal = "thermal";
        /// <summary>No mode with this id is registered yet.</summary>
        public const string NightVision = "night-vision";
        /// <summary>Not registered, so it is only entered from the settings and is not in the cycle.</summary>
        public const string Pair = "pair";
    }

    /// <summary>Rules for switching and suspending visor modes.</summary>
    public static class VisorModeRules
    {
        /// <summary>
        /// The id after the current one, wrapping at the end. An unknown current id gives the first.
        /// An empty list leaves the current id unchanged.
        /// </summary>
        public static string Next(IReadOnlyList<string> ids, string current)
        {
            if (ids.Count == 0)
            {
                return current;
            }

            for (var i = 0; i < ids.Count; i++)
            {
                if (ids[i] == current)
                {
                    return ids[(i + 1) % ids.Count];
                }
            }

            return ids[0];
        }

        /// <summary>True while the mode's overlay must be hidden: in edit mode or during an alert.</summary>
        public static bool Suspended(bool editing, bool alerting)
        {
            return editing || alerting;
        }
    }
}
