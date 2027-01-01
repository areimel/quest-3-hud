using System;
using Hud.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Hud
{
    /// <summary>
    /// Development diagnostic for comparing the drawn controller with the real one: the models turn
    /// see-through with a bright edge, and their poses are logged. Start with tools/deploy.sh --align.
    /// </summary>
    public sealed class ControllerAlignmentView
    {
        const string ShaderPath = "hud/shaders/HudControllerAlign";
        const string Extra = "alignment";
        const long LogEveryMs = 500;

        static readonly Color LeftColour = new Color(0f, 0.9f, 1f);
        static readonly Color RightColour = new Color(1f, 0.55f, 0f);
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static bool? requested;

        sealed class Hand : IDisposable
        {
            public readonly bool Left;
            public readonly InputAction GripPosition, GripRotation, AimPosition, AimRotation, Tracking;
            public Material Material;

            public Hand(bool left)
            {
                Left = left;
                GripPosition = Create("devicePosition", "Vector3");
                GripRotation = Create("deviceRotation", "Quaternion");
                AimPosition = Create("pointerPosition", "Vector3");
                AimRotation = Create("pointerRotation", "Quaternion");
                Tracking = Create("trackingState", "Integer");
            }

            InputAction Create(string control, string type)
            {
                string hand = Left ? "{LeftHand}" : "{RightHand}";
                var action = new InputAction(type: InputActionType.Value,
                    binding: "<XRController>" + hand + "/" + control, expectedControlType: type);
                action.Enable();
                return action;
            }

            public void Dispose()
            {
                GripPosition.Dispose();
                GripRotation.Dispose();
                AimPosition.Dispose();
                AimRotation.Dispose();
                Tracking.Dispose();
                if (Material != null) UnityEngine.Object.Destroy(Material);
            }
        }

        readonly Hand left = new Hand(true);
        readonly Hand right = new Hand(false);
        long loggedMs;
        bool warned;

        /// <summary>A development build started with the boolean intent extra "alignment".</summary>
        public static bool Requested
        {
            get
            {
                if (!requested.HasValue) requested = Debug.isDebugBuild && ReadExtra();
                return requested.Value;
            }
        }

        public ControllerAlignmentView()
        {
            HudLog.Info("controllers", "Alignment view on.");
        }

        /// <summary>Dresses a newly made model. Renderers already hidden stay as they are.</summary>
        public void Attach(GameObject model, bool left)
        {
            var material = MaterialFor(left ? this.left : right);
            if (material == null || model == null) return;

            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || !renderer.enabled) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public void Tick()
        {
            long now = HudTime.Now.UtcMs;
            if (now - loggedMs < LogEveryMs) return;
            loggedMs = now;

            var camera = Camera.main;
            if (camera == null) return;
            // The camera and the controllers share one parent, so local poses are in one space.
            Vector3 head = camera.transform.localPosition;
            Quaternion look = camera.transform.localRotation;

            bool any = Log(left);
            any |= Log(right);
            if (any)
                HudLog.Event(new ControllerHead(head.x, head.y, head.z, look.x, look.y, look.z, look.w), detailed: true);
        }

        public void Dispose()
        {
            left.Dispose();
            right.Dispose();
        }

        static bool Log(Hand hand)
        {
            int tracking = hand.Tracking.ReadValue<int>();
            if (tracking == 0) return false;

            var p = hand.GripPosition.ReadValue<Vector3>();
            var q = hand.GripRotation.ReadValue<Quaternion>();
            HudLog.Event(new ControllerPoses(hand.Left, tracking, p.x, p.y, p.z, q.x, q.y, q.z, q.w), detailed: true);

            p = hand.AimPosition.ReadValue<Vector3>();
            q = hand.AimRotation.ReadValue<Quaternion>();
            HudLog.Event(new ControllerAim(hand.Left, p.x, p.y, p.z, q.x, q.y, q.z, q.w), detailed: true);
            return true;
        }

        Material MaterialFor(Hand hand)
        {
            if (hand.Material != null) return hand.Material;

            var shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported)
            {
                if (!warned) HudLog.Warn("controllers", "The alignment shader is missing or does not compile.");
                warned = true;
                return null;
            }
            hand.Material = new Material(shader) { name = "Controller alignment " + (hand.Left ? "left" : "right") };
            hand.Material.SetColor(ColorId, hand.Left ? LeftColour : RightColour);
            return hand.Material;
        }

        static bool ReadExtra()
        {
            if (Application.platform != RuntimePlatform.Android) return false;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                    return intent.Call<bool>("getBooleanExtra", Extra, false);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
