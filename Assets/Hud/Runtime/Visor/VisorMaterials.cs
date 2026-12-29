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

        static readonly Dictionary<string, Material> TextMaterials = new Dictionary<string, Material>();
        static Shader textShader;
        static Material uiMaterial;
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
        /// The material for text in this font and theme: a copy of the font's own with the theme's halo.
        /// Fallback fonts need no call of their own: with "match material preset" on in TMP Settings,
        /// TextMeshPro draws their glyphs with a copy of this material, shader included.
        /// </summary>
        public static Material Text(TMP_FontAsset font, ThemeTokens theme, bool bent)
        {
            if (font == null || font.material == null) return null;
            bent = bent && Available;
            string key = font.GetInstanceID() + "/" + theme.Halo + "/" + theme.HaloWidth + "/" + theme.HaloOpacity + "/" + bent;
            Material material;
            if (TextMaterials.TryGetValue(key, out material) && material != null) return material;

            material = new Material(font.material) { name = font.name + (bent ? " Visor" : " Flat"), hideFlags = HideFlags.HideAndDontSave };
            var shader = bent ? textShader : Shader.Find(FlatTextShaderName);
            if (shader != null) material.shader = shader;
            ApplyHalo(material, theme, bent);
            TextMaterials[key] = material;
            return material;
        }

        /// <summary>
        /// The outline straddles the glyph's edge, so the face is grown by the same amount to keep its
        /// weight. TextMeshPro reads these values itself to make room around each glyph.
        /// </summary>
        static void ApplyHalo(Material material, ThemeTokens theme, bool bent)
        {
            Color halo = Hud.Ui.ToColor(theme.Halo, Color.black);
            halo.a = theme.HaloOpacity;
            material.EnableKeyword(ShaderUtilities.Keyword_Outline);
            material.SetColor(ShaderUtilities.ID_OutlineColor, halo);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, theme.HaloWidth);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, theme.HaloWidth);

            // The stock shader's underlay is stripped from device builds, because no material in the
            // project uses it. Flat text therefore has the outline alone everywhere, so that the
            // editor pictures match the headset.
            if (bent)
            {
                material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                material.SetColor(ShaderUtilities.ID_UnderlayColor, halo);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
                material.SetFloat(ShaderUtilities.ID_UnderlayDilate, HaloReach);
                material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, HaloSoftness);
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
        }
    }
}
