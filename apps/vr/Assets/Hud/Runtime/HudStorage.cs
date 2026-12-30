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
        /// <summary>The description server's API key, kept apart from state.json, in <see cref="PrivateDir"/>.</summary>
        public static string SecretsPath { get { return Path.Combine(PrivateDir, "scan-secrets.json"); } }

        static string privateDir;

        /// <summary>
        /// Where the key and the saved scans go. On the headset this is the app's internal no-backup
        /// folder: other apps and a USB file browser cannot read it, and cloud backup leaves it out,
        /// unlike the persistent data folder. Elsewhere it is the persistent data folder.
        /// </summary>
        static string PrivateDir
        {
            get
            {
                if (privateDir != null) return privateDir;
                privateDir = Application.persistentDataPath;
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var files = activity.Call<AndroidJavaObject>("getNoBackupFilesDir"))
                    {
                        string path = files.Call<string>("getAbsolutePath");
                        if (!string.IsNullOrEmpty(path)) privateDir = path;
                    }
                }
                catch (Exception e) { Debug.LogWarning("[HUD] No internal storage, using the data folder: " + e.Message); }
#endif
                return privateDir;
            }
        }
        /// <summary>Saved scans and their pictures, which show the wearer's surroundings.</summary>
        public static string ScansDir { get { return Path.Combine(PrivateDir, "scans"); } }

        public static ThemeStore LoadThemes() { return new ThemeStore(ShippedJson("hud/themes")); }

        public static ProfileStore LoadProfiles()
        {
            return new ProfileStore(ShippedJson("hud/profiles"), ProfilesDir, message => Debug.LogWarning("[HUD] " + message));
        }

        public static AppState LoadState()
        {
            AppState state;
            string error;
            if (!HudJson.TryReadFile(StatePath, out state, out error))
            {
                KeepUnreadableState(error);
                state = new AppState();
            }
            state.Normalise();
            return state;
        }

        /// <summary>Notes and the timer live in this file, so one that cannot be read is kept, not overwritten.</summary>
        static void KeepUnreadableState(string error)
        {
            try
            {
                if (!File.Exists(StatePath)) return;
                File.Copy(StatePath, Path.ChangeExtension(StatePath, ".bad"), true);
                Debug.LogWarning("[HUD] Could not read state.json (" + error + "). A copy was kept as state.bad.");
            }
            catch (IOException e) { Debug.LogWarning("[HUD] Could not read or copy state.json: " + e.Message); }
            catch (UnauthorizedAccessException e) { Debug.LogWarning("[HUD] Could not read or copy state.json: " + e.Message); }
        }

        public static bool SaveState(AppState state) { return HudJson.TryWriteFile(StatePath, state); }

        public static ScanCatalogStore OpenScans()
        {
            return new ScanCatalogStore(ScansDir, message => Debug.LogWarning("[HUD] " + message));
        }

        /// <summary>Never logs why reading failed: the reason can quote the key.</summary>
        public static ScanSecrets LoadSecrets()
        {
            ScanSecrets secrets;
            if (!HudJson.TryReadFile(SecretsPath, out secrets))
            {
                if (File.Exists(SecretsPath)) Debug.LogWarning("[HUD] Could not read scan-secrets.json.");
                secrets = new ScanSecrets();
            }
            secrets.ApiKey = ApiKeyText.Clean(secrets.ApiKey);
            return secrets;
        }

        public static bool SaveSecrets(ScanSecrets secrets) { return HudJson.TryWriteFile(SecretsPath, secrets); }

        /// <summary>Shipped JSON files in name order; a numeric prefix on the file name sets the order.</summary>
        static IEnumerable<string> ShippedJson(string folder)
        {
            var assets = Resources.LoadAll<TextAsset>(folder);
            Array.Sort(assets, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var asset in assets) yield return asset.text;
        }
    }
}
