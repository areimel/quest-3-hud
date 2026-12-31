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
        /// <summary>The session logs, one file each. Readable over USB, so they hold nothing secret.</summary>
        public static string LogsDir { get { return Path.Combine(Application.persistentDataPath, "logs"); } }
        /// <summary>The description server's API key, kept apart from state.json, in <see cref="PrivateDir"/>.</summary>
        public static string SecretsPath { get { return Path.Combine(PrivateDir, "scan-secrets.json"); } }

        /// <summary>The paired PC or phone and the secret shared with it, one file each.</summary>
        static string PairingPath(PeerKind kind)
        {
            return Path.Combine(PrivateDir, kind == PeerKind.Phone ? "pairing-phone.json" : "pairing.json");
        }
        /// <summary>The revision of every synced document.</summary>
        static string SyncIndexPath { get { return Path.Combine(PrivateDir, "sync.json"); } }
        /// <summary>Scan pictures still to be fetched from the PC.</summary>
        static string LackingPicturesPath { get { return Path.Combine(PrivateDir, "sync-pictures.json"); } }

        static string privateDir;
        /// <summary>The headset gave no internal folder, so <see cref="PrivateDir"/> can be read over USB.</summary>
        static bool privateDirExposed = false;

        /// <summary>
        /// Where the key and the saved scans go. On the headset this is the app's internal no-backup
        /// folder: other apps and a USB file browser cannot read it, and cloud backup leaves it out,
        /// unlike the persistent data folder. Elsewhere it is the persistent data folder. A headset that
        /// gives no such folder also falls back to it, and then no secret is written (<see cref="MayKeep"/>).
        /// </summary>
        static string PrivateDir
        {
            get
            {
                if (privateDir != null) return privateDir;
                privateDir = Application.persistentDataPath;
#if UNITY_ANDROID && !UNITY_EDITOR
                privateDirExposed = true;
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var files = activity.Call<AndroidJavaObject>("getNoBackupFilesDir"))
                    {
                        string path = files.Call<string>("getAbsolutePath");
                        if (!string.IsNullOrEmpty(path))
                        {
                            privateDir = path;
                            privateDirExposed = false;
                        }
                    }
                }
                catch (Exception e) { HudLog.Warn("storage", "No internal storage, using the data folder: " + e.Message); }
#endif
                return privateDir;
            }
        }
        /// <summary>A file with a secret in it is only written where a USB file browser cannot read it.</summary>
        static bool MayKeep(string secret)
        {
            // PrivateDir is asked first, as it is what finds out.
            if (string.IsNullOrEmpty(secret) || (PrivateDir != null && !privateDirExposed)) return true;
            HudLog.Warn("storage", "No internal storage, so a secret was not saved.");
            return false;
        }

        /// <summary>Saved scans and their pictures, which show the wearer's surroundings.</summary>
        public static string ScansDir { get { return Path.Combine(PrivateDir, "scans"); } }

        public static ThemeStore LoadThemes() { return new ThemeStore(ShippedJson("hud/themes")); }

        public static ProfileStore LoadProfiles()
        {
            return new ProfileStore(ShippedJson("hud/profiles"), ProfilesDir, message => HudLog.Warn("storage", message));
        }

        /// <summary>
        /// The shipped arrangements, by which the link tells an untouched profile from an edited one.
        /// </summary>
        public static ShippedProfiles LoadShippedProfiles() { return new ShippedProfiles(ShippedJson("hud/profiles")); }

        /// <summary>
        /// True when the last <see cref="LoadState"/> found no readable file, so its content is new rather
        /// than the wearer's.
        /// </summary>
        public static bool StateWasLost { get; private set; }

        public static AppState LoadState()
        {
            AppState state;
            string error;
            StateWasLost = !HudJson.TryReadFile(StatePath, out state, out error);
            if (StateWasLost)
            {
                KeepUnreadableState();
                state = new AppState();
            }
            state.Normalise();
            return state;
        }

        /// <summary>Notes and the timer live in this file, so one that cannot be read is kept, not overwritten.</summary>
        static void KeepUnreadableState()
        {
            try
            {
                if (!File.Exists(StatePath)) return;
                File.Copy(StatePath, Path.ChangeExtension(StatePath, ".bad"), true);
                // The reason is left out: a JSON error can quote the value it tripped on, such as a note.
                HudLog.Warn("storage", "Could not read state.json. A copy was kept as state.bad.");
            }
            catch (IOException e) { HudLog.Warn("storage", "Could not read or copy state.json: " + e.Message); }
            catch (UnauthorizedAccessException e) { HudLog.Warn("storage", "Could not read or copy state.json: " + e.Message); }
        }

        public static bool SaveState(AppState state) { return HudJson.TryWriteFile(StatePath, state); }

        public static ScanCatalogStore OpenScans()
        {
            return new ScanCatalogStore(ScansDir, message => HudLog.Warn("storage", message));
        }

        /// <summary>Never logs why reading failed: the reason can quote the key.</summary>
        public static ScanSecrets LoadSecrets()
        {
            ScanSecrets secrets;
            if (!HudJson.TryReadFile(SecretsPath, out secrets))
            {
                if (File.Exists(SecretsPath)) HudLog.Warn("storage", "Could not read scan-secrets.json.");
                secrets = new ScanSecrets();
            }
            secrets.ApiKey = ApiKeyText.Clean(secrets.ApiKey);
            return secrets;
        }

        public static bool SaveSecrets(ScanSecrets secrets)
        {
            return MayKeep(secrets.ApiKey) && HudJson.TryWriteFile(SecretsPath, secrets);
        }

        /// <summary>Null when this headset is not paired. Never logs why reading failed, like the key.</summary>
        public static PairingRecord LoadPairing(PeerKind kind)
        {
            string path = PairingPath(kind);
            PairingRecord record;
            if (HudJson.TryReadFile(path, out record))
            {
                record.Normalise();
                if (record.IsFor(kind)) return record;
            }
            if (File.Exists(path)) HudLog.Warn("storage", Path.GetFileName(path) + " holds no usable pairing.");
            return null;
        }

        public static bool SavePairing(PeerKind kind, PairingRecord record)
        {
            return MayKeep(record.Secret) && HudJson.TryWriteFile(PairingPath(kind), record);
        }

        public static bool DeletePairing(PeerKind kind)
        {
            string path = PairingPath(kind);
            try
            {
                // The temporary file first, or an interrupted delete could bring the pairing back.
                File.Delete(path + HudJson.TempSuffix);
                File.Delete(path);
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            // At least the secret must go.
            return SavePairing(kind, new PairingRecord());
        }

        /// <param name="index">Never null; a new one unless the file could be read.</param>
        public static StoredIndex LoadSyncIndex(out SyncIndex index)
        {
            var found = StoredIndex.Read;
            if (!HudJson.TryReadFile(SyncIndexPath, out index))
            {
                bool exists = File.Exists(SyncIndexPath) || File.Exists(SyncIndexPath + HudJson.TempSuffix);
                found = exists ? StoredIndex.Unreadable : StoredIndex.Missing;
                if (exists) HudLog.Warn("storage", "Could not read sync.json.");
                index = new SyncIndex();
            }
            index.Normalise();
            return found;
        }

        public static bool SaveSyncIndex(SyncIndex index) { return HudJson.TryWriteFile(SyncIndexPath, index); }

        public static Dictionary<string, ScanPictureInfo> LoadLackingPictures()
        {
            Dictionary<string, ScanPictureInfo> lacking;
            return HudJson.TryReadFile(LackingPicturesPath, out lacking) ? lacking : null;
        }

        public static bool SaveLackingPictures(Dictionary<string, ScanPictureInfo> lacking)
        {
            return HudJson.TryWriteFile(LackingPicturesPath, lacking);
        }

        /// <summary>Shipped JSON files in name order; a numeric prefix on the file name sets the order.</summary>
        static IEnumerable<string> ShippedJson(string folder)
        {
            var assets = Resources.LoadAll<TextAsset>(folder);
            Array.Sort(assets, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var asset in assets) yield return asset.text;
        }
    }
}
