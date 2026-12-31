using Hud.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Hud
{
    /// <summary>
    /// Shows Meta's Touch Plus models in place of the template's generic controller when
    /// tools/fetch-meta-controllers.sh has put them in the project. Without them the template stays.
    /// </summary>
    public sealed class ControllerModels
    {
        public const string DefaultFolder = "MetaTouchPlus";
        const string TemplateName = "UniversalController";
        const string MissingMessage = "Meta controller models not found; run tools/fetch-meta-controllers.sh";

        // From Meta's model space to the OpenXR grip pose. Neither value needs mirroring: X is zero.
        static readonly Vector3 GripOffsetPosition = new Vector3(0f, -0.020f, 0.046f);
        static readonly Vector3 GripOffsetEuler = new Vector3(60f, 0f, 0f);

        sealed class Hand
        {
            public bool Left;
            public string VisualName;
            public GameObject Prefab;
            public RuntimeAnimatorController Animation;
            public Material Material;
            public GameObject Holder, Template;
            public ControllerVisual Visual;
            public bool TemplateWasActive;
        }

        readonly Hand[] hands;
        readonly bool available;
        Color accent = Color.white;

        public ControllerModels(HudApp app, string folder = DefaultFolder)
        {
            hands = new[] { Load(folder, true), Load(folder, false) };
            available = true;
            foreach (var hand in hands)
                if (hand.Prefab == null || hand.Animation == null) available = false;

            if (!available)
            {
                HudLog.Info("controllers", MissingMessage);
                return;
            }
            // The HUD outlives scene loads; the controllers do not.
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        /// <summary>Whether both hands are showing Meta's models.</summary>
        public bool UsingMetaModels
        {
            get
            {
                foreach (var hand in hands)
                    if (hand.Holder == null) return false;
                return true;
            }
        }

        public void Apply(Color accent)
        {
            this.accent = accent;
            if (!available) return;
            Attach();
            foreach (var hand in hands)
                if (hand.Visual != null) hand.Visual.SetAccent(accent);
        }

        public void Dispose()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            foreach (var hand in hands)
            {
                Detach(hand);
                if (hand.Material != null) Object.Destroy(hand.Material);
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Attach(); }

        static Hand Load(string folder, bool left)
        {
            string side = left ? "Left" : "Right";
            var hand = new Hand
            {
                Left = left,
                VisualName = side + " Controller Visual",
                Prefab = Resources.Load<GameObject>(folder + "/MetaQuestTouchPlus_" + side),
                Animation = Resources.Load<RuntimeAnimatorController>(folder + "/MetaQuestTouchPlus" + side + "Animation")
            };
            var albedo = Resources.Load<Texture2D>(folder + "/MetaQuestTouchPlus_" + side + "_BaseColor_AO_AlphaRoughness");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (albedo != null && shader != null)
            {
                hand.Material = new Material(shader) { name = "Touch Plus " + side + " (HUD)" };
                hand.Material.SetTexture("_BaseMap", albedo);
                hand.Material.SetFloat("_Smoothness", 0.35f);
                hand.Material.SetFloat("_Metallic", 0f);
            }
            return hand;
        }

        void Attach()
        {
            Transform[] all = null;
            foreach (var hand in hands)
            {
                if (hand.Holder != null) continue;
                Detach(hand);
                // The visuals may be inactive: they are switched on when a controller is picked up.
                if (all == null) all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var candidate in all)
                {
                    if (candidate.name != hand.VisualName) continue;
                    Swap(hand, candidate);
                    break;
                }
            }
        }

        void Swap(Hand hand, Transform visual)
        {
            // The template turns and mirrors its visual. The holder undoes that, so that the offsets
            // below are in the controller's own space and Meta's models are not mirrored.
            var holder = new GameObject("Meta Touch Plus").transform;
            holder.SetParent(visual, false);
            var scale = visual.localScale;
            var unturn = Quaternion.Inverse(visual.localRotation);
            var unscale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            holder.localScale = unscale;
            holder.localRotation = unturn;
            holder.localPosition = Vector3.Scale(unscale, unturn * -visual.localPosition);

            var offset = new GameObject("Grip offset").transform;
            offset.SetParent(holder, false);
            offset.localPosition = GripOffsetPosition;
            offset.localEulerAngles = GripOffsetEuler;

            var model = Object.Instantiate(hand.Prefab, offset, false);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                // The battery quad needs Meta's own shader; without it, it would show the albedo.
                if (renderer.name.Contains("batteryIndicator")) renderer.enabled = false;
                else if (hand.Material != null) Dress(renderer, hand.Material);
            }

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = hand.Animation;
            animator.applyRootMotion = false;

            hand.Visual = model.AddComponent<ControllerVisual>();
            hand.Visual.Bind(animator, hand.Left, accent);
            hand.Holder = holder.gameObject;

            var template = visual.Find(TemplateName);
            if (template == null) return;
            hand.Template = template.gameObject;
            hand.TemplateWasActive = hand.Template.activeSelf;
            hand.Template.SetActive(false);
        }

        static void Dress(Renderer renderer, Material material)
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Detach(Hand hand)
        {
            // Not Unity's null test: a destroyed model that was never active still holds input actions.
            if (!ReferenceEquals(hand.Visual, null)) hand.Visual.Release();
            if (hand.Holder != null) Object.Destroy(hand.Holder);
            if (hand.Template != null) hand.Template.SetActive(hand.TemplateWasActive);
            hand.Visual = null;
            hand.Holder = null;
            hand.Template = null;
        }
    }
}
