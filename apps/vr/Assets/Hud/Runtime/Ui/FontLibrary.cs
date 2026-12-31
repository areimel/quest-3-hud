using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Hud
{
    /// <summary>
    /// Turns the open-licence TTF files in Resources/hud/fonts into TextMeshPro fonts on demand,
    /// so adding a theme font is a matter of dropping in a file.
    /// </summary>
    public static class FontLibrary
    {
        public const string ResourceFolder = "hud/fonts/";

        /// <summary>Atlas room around each glyph, in texels: enough for the text glow.</summary>
        internal const int AtlasPadding = 12;
        /// <summary>The padding the themes' halo widths were chosen against.</summary>
        internal const int HaloPadding = 8;

        static readonly Dictionary<string, TMP_FontAsset> Cache = new Dictionary<string, TMP_FontAsset>();

        /// <summary>Returns the named font, or TextMeshPro's default if it is missing.</summary>
        public static TMP_FontAsset Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return TMP_Settings.defaultFontAsset;
            TMP_FontAsset asset;
            if (Cache.TryGetValue(name, out asset) && asset != null) return asset;

            var font = Resources.Load<Font>(ResourceFolder + name);
            if (font != null)
            {
                asset = TMP_FontAsset.CreateFontAsset(font, 72, AtlasPadding, GlyphRenderMode.SDFAA, 1024, 1024,
                    AtlasPopulationMode.Dynamic, true);
            }
            if (asset == null)
            {
                HudLog.Warn("ui", "Font '" + name + "' could not be loaded; using the default font.");
                asset = TMP_Settings.defaultFontAsset;
            }
            else
            {
                asset.name = name;
                asset.hideFlags = HideFlags.HideAndDontSave;
                var fallback = TMP_Settings.defaultFontAsset;
                if (fallback != null) asset.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
                AlignDigits(asset);
            }
            Cache[name] = asset;
            return asset;
        }

        /// <summary>
        /// Gives every digit the width of the widest, so a running clock does not jitter. TextMeshPro
        /// cannot switch on a font's own tabular figures.
        /// </summary>
        static void AlignDigits(TMP_FontAsset asset)
        {
            const string Digits = "0123456789";
            if (!asset.TryAddCharacters(Digits)) return;

            float widest = 0f;
            foreach (char digit in Digits)
                widest = Mathf.Max(widest, asset.characterLookupTable[digit].glyph.metrics.horizontalAdvance);
            foreach (char digit in Digits)
            {
                var glyph = asset.characterLookupTable[digit].glyph;
                var metrics = glyph.metrics;
                metrics.horizontalBearingX += (widest - metrics.horizontalAdvance) * 0.5f;
                metrics.horizontalAdvance = widest;
                glyph.metrics = metrics;
            }
        }
    }
}
