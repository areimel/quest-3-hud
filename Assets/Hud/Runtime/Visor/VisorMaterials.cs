using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The shaders that bend the flat HUD onto the curved visor, and the shader globals they share.
    /// If either shader is missing neither is used: a half-bent HUD would be worse than a flat one.
    /// </summary>
    public static class VisorMaterials
    {
        const string TextShaderPath = "hud/shaders/HudVisorText";
        const string UiShaderPath = "hud/shaders/HudVisorUI";

        static readonly int WorldToSurfaceId = Shader.PropertyToID("_HudVisorWorldToSurface");
        static readonly int SurfaceToWorldId = Shader.PropertyToID("_HudVisorSurfaceToWorld");
        static readonly int RadiusId = Shader.PropertyToID("_HudVisorRadius");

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
        /// Makes a font draw bent. Safe to call again. Fallback fonts need no call of their own: with
        /// "match material preset" on in TMP Settings, TextMeshPro draws their glyphs with a copy of the
        /// main font's material, shader included. That is also why this must run before the font is used.
        /// </summary>
        public static void ApplyTo(TMP_FontAsset font)
        {
            if (font == null || font.material == null || !Available) return;
            if (font.material.shader != textShader) font.material.shader = textShader;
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
