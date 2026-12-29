using System;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>Where HUD data lives: shipped defaults in Resources, the wearer's data on the headset.</summary>
    public static class HudStorage
    {
        public static string StatePath { get { return Path.Combine(Application.persistentDataPath, "state.json"); } }
        public static string ProfilesDir { get { return Path.Combine(Application.persistentDataPath, "profiles"); } }

        public static ThemeStore LoadThemes() { return new ThemeStore(ShippedJson("hud/themes")); }

        public static ProfileStore LoadProfiles()
        {
            return new ProfileStore(ShippedJson("hud/profiles"), ProfilesDir, message => Debug.LogWarning("[HUD] " + message));
        }

        public static AppState LoadState()
        {
            AppState state;
            if (!HudJson.TryReadFile(StatePath, out state)) state = new AppState();
            state.Normalise();
            return state;
        }

        public static bool SaveState(AppState state) { return HudJson.TryWriteFile(StatePath, state); }

        /// <summary>Shipped JSON files in name order; a numeric prefix on the file name sets the order.</summary>
        static IEnumerable<string> ShippedJson(string folder)
        {
            var assets = Resources.LoadAll<TextAsset>(folder);
            Array.Sort(assets, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var asset in assets) yield return asset.text;
        }
    }
}
