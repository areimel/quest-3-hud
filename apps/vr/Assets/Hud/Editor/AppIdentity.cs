using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Hud.Editor
{
    /// <summary>
    /// The name and icon the headset's app library shows, applied from code so every APK build has
    /// them. The app is still in development, so the name says so. The application id is left alone:
    /// changing it would install a second app without the saved settings and pairings.
    /// </summary>
    public static class AppIdentity
    {
        const string DisplayName = "VR HUD - dev";
        const string IconFolder = "Assets/Hud/Icon/";

        public static void Apply()
        {
            PlayerSettings.productName = DisplayName;

            Texture2D background = LoadIcon("icon-background.png");
            Texture2D foreground = LoadIcon("icon-foreground.png");
            Texture2D flat = LoadIcon("icon-legacy.png");

            foreach (PlatformIconKind kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
            {
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (PlatformIcon icon in icons)
                {
                    // Only adaptive icons have layers: the background, then the foreground.
                    if (icon.maxLayerCount > 1) icon.SetTextures(background, foreground);
                    else icon.SetTextures(flat);
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }
            AssetDatabase.SaveAssets();
        }

        static Texture2D LoadIcon(string file)
        {
            string path = IconFolder + file;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new BuildFailedException("[HUD] The app icon is missing: " + Path.GetFullPath(path));

            if (importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed
                || importer.npotScale != TextureImporterNPOTScale.None)
            {
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
