// The hands' pinch feedback comes from XRI's affordance system, which XRI marks obsolete.
#pragma warning disable 618
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.Receiver.Rendering;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.State;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.Theme;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.Theme.Primitives;

namespace Hud
{
    /// <summary>
    /// Gives the scene's tracked hands a look close to Meta's default: a translucent dark grey fill,
    /// a light outline and fingertips that light up in the theme's accent. Only runtime copies of the
    /// sample's materials are changed.
    /// </summary>
    public sealed class HudHands
    {
        static readonly Color Fill = new Color32(0x2B, 0x2B, 0x2B, 0x99);
        static readonly Color Edge = new Color32(0xE6, 0xE6, 0xE6, 0xCC);

        static readonly int FillId = Shader.PropertyToID("_MainColor");
        static readonly int EdgeId = Shader.PropertyToID("_EdgeColor");
        static readonly int[] FingerIds =
        {
            Shader.PropertyToID("_ThumbColor"),
            Shader.PropertyToID("_FingerColor_1"),
            Shader.PropertyToID("_FingerColor_2"),
            Shader.PropertyToID("_FingerColor_3"),
            Shader.PropertyToID("_FingerColor_4")
        };

        struct Swap
        {
            public SkinnedMeshRenderer Renderer;
            public Transform Visual;
            public int Index;
            public Material Source;
        }

        readonly List<Swap> swaps = new List<Swap>();
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        Color accent;
        bool applied;

        public HudHands(HudApp app)
        {
            // The HUD outlives scene loads; the hands do not.
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>How many hand renderers are wearing the HUD's look.</summary>
        public int Restyled
        {
            get
            {
                int count = 0;
                foreach (var swap in swaps)
                    if (swap.Renderer != null) count++;
                return count;
            }
        }

        public void Apply(Color accent)
        {
            this.accent = accent;
            applied = true;
            swaps.RemoveAll(swap => swap.Renderer == null);
            if (swaps.Count == 0) Find();

            foreach (var copy in copies.Values) Paint(copy);
            // Pinch feedback writes over the material through property blocks, so it is tinted too.
            foreach (var swap in swaps)
                foreach (var receiver in swap.Visual.GetComponentsInChildren<ColorMaterialPropertyAffordanceReceiver>(true))
                    Tint(receiver);
        }

        public void Dispose()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            foreach (var swap in swaps)
                if (swap.Renderer != null) SetMaterial(swap.Renderer, swap.Index, swap.Source);
            swaps.Clear();
            foreach (var copy in copies.Values) Object.Destroy(copy);
            copies.Clear();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (applied) Apply(accent);
        }

        void Find()
        {
            // The visuals start inactive: they are switched on when hand tracking takes over.
            var renderers = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var renderer in renderers)
            {
                var visual = VisualOf(renderer.transform);
                if (visual == null) continue;

                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    // The other slot is a depth-only pass with no colours.
                    var source = materials[i];
                    if (source == null || !source.HasProperty(FillId) || !source.HasProperty(EdgeId)) continue;

                    Material copy;
                    if (!copies.TryGetValue(source, out copy))
                    {
                        copy = new Material(source) { name = source.name + " (HUD)" };
                        copies.Add(source, copy);
                    }
                    SetMaterial(renderer, i, copy);
                    swaps.Add(new Swap { Renderer = renderer, Visual = visual, Index = i, Source = source });
                    break;
                }
            }
        }

        static Transform VisualOf(Transform child)
        {
            for (var t = child; t != null; t = t.parent)
                if (t.name == "LeftHandQuestVisual" || t.name == "RightHandQuestVisual") return t;
            return null;
        }

        static void SetMaterial(Renderer renderer, int index, Material material)
        {
            var materials = renderer.sharedMaterials;
            materials[index] = material;
            renderer.sharedMaterials = materials;
        }

        void Paint(Material material)
        {
            material.SetColor(FillId, Fill);
            material.SetColor(EdgeId, Edge);
            // Clear at rest; pinch feedback raises the alpha.
            var rest = new Color(accent.r, accent.g, accent.b, 0f);
            foreach (int id in FingerIds)
                if (material.HasProperty(id)) material.SetColor(id, rest);
        }

        /// <summary>Recolours a feedback theme for every interaction state, keeping each state's strength.</summary>
        void Tint(ColorMaterialPropertyAffordanceReceiver receiver)
        {
            var source = receiver.affordanceTheme ?? receiver.affordanceThemeDatum?.Value;
            if (source == null) return;
            var color = receiver.colorPropertyName == "_EdgeColor" ? Edge : accent;

            var states = new List<AffordanceThemeData<Color>>();
            for (byte i = 0; i <= AffordanceStateShortcuts.focused; i++)
            {
                var data = source.GetAffordanceThemeDataForIndex(i);
                if (data == null) break;
                states.Add(new AffordanceThemeData<Color>
                {
                    stateName = data.stateName,
                    animationStateStartValue = Recolor(color, data.animationStateStartValue.a),
                    animationStateEndValue = Recolor(color, data.animationStateEndValue.a)
                });
            }

            // A copy: the source may be an asset shared with the sample.
            var theme = new ColorAffordanceTheme();
            theme.CopyFrom(source);
            theme.SetAffordanceThemeDataList(states);
            // The template is read when a receiver first wakes; an awake one already holds its own copy.
            receiver.affordanceThemeDatum = new ColorAffordanceThemeDatumProperty(theme);
            receiver.affordanceTheme?.SetAffordanceThemeDataList(states);
        }

        static Color Recolor(Color color, float alpha) { return new Color(color.r, color.g, color.b, alpha); }
    }
}
