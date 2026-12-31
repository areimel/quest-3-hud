using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The materials the HUD is drawn with: the shaders that bend it onto the curved visor, the globals
    /// they share, and the dark halo that keeps text legible over a real room.
    /// If either shader is missing neither is used: a half-bent HUD would be worse than a flat one.
    /// </summary>
    public static class VisorMaterials
    {
        const string TextShaderPath = "hud/shaders/HudVisorText";
        const string UiShaderPath = "hud/shaders/HudVisorUI";
        const string FlatTextShaderName = "TextMeshPro/Mobile/Distance Field";

        /// <summary>
        /// Reach and softness of the shadow beyond the outline, as shares of what the font atlas has
        /// left. More would darken neighbouring letters.
        /// </summary>
        const float HaloReach = 0.4f, HaloSoftness = 0.4f;

        static readonly int WorldToSurfaceId = Shader.PropertyToID("_HudVisorWorldToSurface");
        static readonly int SurfaceToWorldId = Shader.PropertyToID("_HudVisorSurfaceToWorld");
        static readonly int RadiusId = Shader.PropertyToID("_HudVisorRadius");
        static readonly int FxAmountId = Shader.PropertyToID("_FxAmount");

        static readonly Dictionary<string, Material> TextMaterials = new Dictionary<string, Material>();
        static Shader textShader;
        static Material uiMaterial, pictureMaterial;
        static bool loaded, available;

        /// <summary>False when the HUD is drawn flat because a shader could not be loaded.</summary>
        public static bool Available
        {
            get
            {
                Load();
                return available;
            }
        }

        /// <summary>The material shared by every Image, or null for Unity's own when unavailable.</summary>
        public static Material Ui
        {
            get
            {
                Load();
                return uiMaterial;
            }
        }

        /// <summary>
        /// The material for camera crops and other pictures: bent like <see cref="Ui"/> but with no
        /// effects, so they show true. Null when unavailable.
        /// </summary>
        public static Material Picture
        {
            get
            {
                Load();
                return pictureMaterial;
            }
        }

        /// <summary>
        /// The material for text in this font and theme: a copy of the font's own with the theme's halo.
        /// Fallback fonts need no call of their own: with "match material preset" on in TMP Settings,
        /// TextMeshPro draws their glyphs with a copy of this material, shader included.
        /// </summary>
        public static Material Text(TMP_FontAsset font, ThemeTokens theme, bool bent)
        {
            return Text(font, theme, bent, theme.Size(TextRole.Body));
        }

        /// <summary>
        /// As above, for text of a given size. TextMeshPro measures outlines as a share of the text's
        /// size, so one material would give large numerals a heavy cartoon outline. Above body size the
        /// share shrinks to keep the halo equally thick on the glass; each size has its own material.
        /// </summary>
        public static Material Text(TMP_FontAsset font, ThemeTokens theme, bool bent, float fontSize)
        {
            if (font == null || font.material == null) return null;
            bent = bent && Available;
            float share = Mathf.Min(1f, theme.Size(TextRole.Body) / Mathf.Max(1f, fontSize));
            string key = font.GetInstanceID() + "/" + theme.Halo + "/" + theme.HaloWidth + "/" + theme.HaloOpacity
                + "/" + share.ToString("0.000") + "/" + bent;
            var dials = VisorEffects.Current;
            float glow = bent ? dials.Glow : 0f;
            if (glow > 0f) key += "/" + theme.Primary + "/" + glow.ToString("0.000") + "/" + dials.GlowReach.ToString("0.000");
            Material material;
            if (TextMaterials.TryGetValue(key, out material) && material != null) return material;

            material = new Material(font.material) { name = font.name + (bent ? " Visor" : " Flat"), hideFlags = HideFlags.HideAndDontSave };
            var shader = bent ? textShader : Shader.Find(FlatTextShaderName);
            if (shader != null) material.shader = shader;
            // Halo and bold weight are shares of the atlas padding, so the wider padding the glow
            // needs would thicken both.
            float fit = font.atlasPadding == FontLibrary.AtlasPadding
                ? (float)FontLibrary.HaloPadding / FontLibrary.AtlasPadding : 1f;
            material.SetFloat(ShaderUtilities.ID_WeightBold, material.GetFloat(ShaderUtilities.ID_WeightBold) * fit);
            ApplyGlow(material, theme, glow, dials.GlowReach);
            ApplyHalo(material, theme, bent, share * fit);
            TextMaterials[key] = material;
            return material;
        }

        /// <summary>
        /// Coloured light around bent text. TextMeshPro pads glyphs for it when the keyword is on,
        /// and <see cref="ApplyHalo"/> then works out the shader ratios.
        /// </summary>
        static void ApplyGlow(Material material, ThemeTokens theme, float strength, float reach)
        {
            if (strength <= 0f)
            {
                material.DisableKeyword(ShaderUtilities.Keyword_Glow);
                return;
            }
            Color color = Hud.Ui.ToColor(theme.Primary, Color.white);
            color.a = strength;
            material.EnableKeyword(ShaderUtilities.Keyword_Glow);
            material.SetColor(ShaderUtilities.ID_GlowColor, color);
            material.SetFloat(ShaderUtilities.ID_GlowOffset, 0f);
            material.SetFloat(ShaderUtilities.ID_GlowOuter, reach);
        }

        /// <summary>
        /// The outline straddles the glyph's edge, so the face is grown by the same amount to keep its
        /// weight. TextMeshPro reads these values itself to make room around each glyph.
        /// </summary>
        static void ApplyHalo(Material material, ThemeTokens theme, bool bent, float share)
        {
            Color halo = Hud.Ui.ToColor(theme.Halo, Color.black);
            halo.a = theme.HaloOpacity;
            material.EnableKeyword(ShaderUtilities.Keyword_Outline);
            material.SetColor(ShaderUtilities.ID_OutlineColor, halo);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, theme.HaloWidth * share);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, theme.HaloWidth * share);

            // The stock shader's underlay is stripped from device builds, because no material in the
            // project uses it. Flat text therefore has the outline alone everywhere, so that the
            // editor pictures match the headset.
            if (bent)
            {
                material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                material.SetColor(ShaderUtilities.ID_UnderlayColor, halo);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
                material.SetFloat(ShaderUtilities.ID_UnderlayDilate, HaloReach * share);
                material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, HaloSoftness * share);
            }
            else material.DisableKeyword(ShaderUtilities.Keyword_Underlay);
            ShaderUtilities.UpdateShaderRatios(material);
        }

        public static void SetGlobals(Matrix4x4 worldToSurface, Matrix4x4 surfaceToWorld, float radius)
        {
            Shader.SetGlobalMatrix(WorldToSurfaceId, worldToSurface);
            Shader.SetGlobalMatrix(SurfaceToWorldId, surfaceToWorld);
            Shader.SetGlobalFloat(RadiusId, radius);
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;

            textShader = Resources.Load<Shader>(TextShaderPath);
            var uiShader = Resources.Load<Shader>(UiShaderPath);
            available = textShader != null && textShader.isSupported && uiShader != null && uiShader.isSupported;
            if (!available)
            {
                Debug.LogWarning("[HUD] The visor shaders in Resources/hud/shaders are missing or do not compile; the HUD will be drawn flat.");
                return;
            }
            uiMaterial = new Material(uiShader) { name = "Hud Visor UI", hideFlags = HideFlags.HideAndDontSave };
            pictureMaterial = new Material(uiShader) { name = "Hud Visor Picture", hideFlags = HideFlags.HideAndDontSave };
            pictureMaterial.SetFloat(FxAmountId, 0f);
        }
    }
}
