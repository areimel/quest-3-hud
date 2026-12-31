using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hud
{
    /// <summary>
    /// Moves one Meta controller model's buttons, stick and triggers from the Input System, and
    /// lights a small glow on each control the wearer is touching.
    /// </summary>
    public sealed class ControllerVisual : MonoBehaviour
    {
        const float MarkMetres = 0.008f;
        const float MarkLift = 0.001f;
        const float MarkAlpha = 0.9f;
        const int DiscPixels = 64;

        static readonly int Button1Id = Animator.StringToHash("Button 1");
        static readonly int Button2Id = Animator.StringToHash("Button 2");
        static readonly int Button3Id = Animator.StringToHash("Button 3");
        static readonly int TriggerId = Animator.StringToHash("Trigger");
        static readonly int GripId = Animator.StringToHash("Grip");
        static readonly int JoyXId = Animator.StringToHash("Joy X");
        static readonly int JoyYId = Animator.StringToHash("Joy Y");

        struct Mark
        {
            public ControllerTouch Control;
            public SpriteRenderer Renderer;
        }

        readonly List<Mark> marks = new List<Mark>();
        readonly List<InputAction> actions = new List<InputAction>();
        InputAction primaryTouched, secondaryTouched, stickTouched, thumbrestTouched, triggerTouched;
        InputAction primary, secondary, menu, trigger, grip, stick;
        Animator animator;
        Texture2D disc;
        Sprite sprite;
        Material material;
        bool leftHand;

        public ControllerPose Current { get; private set; }

        /// <summary>
        /// Binds to a freshly instantiated model in its rest pose. The mark positions are measured
        /// in the space of the animator's parent.
        /// </summary>
        public void Bind(Animator animator, bool leftHand, Color accent)
        {
            Release();
            this.animator = animator;
            this.leftHand = leftHand;

            primary = Create("primaryButton");
            secondary = Create("secondaryButton");
            menu = Create("menu");
            trigger = Create("trigger");
            grip = Create("grip");
            stick = Create("thumbstick", "Vector2");
            primaryTouched = Create("primaryTouched");
            secondaryTouched = Create("secondaryTouched");
            stickTouched = Create("thumbstickTouched");
            thumbrestTouched = Create("thumbrestTouched");
            triggerTouched = Create("triggerTouched");

            BuildMarks();
            SetAccent(accent);
        }

        public void SetAccent(Color accent)
        {
            var color = new Color(accent.r, accent.g, accent.b, MarkAlpha);
            foreach (var mark in marks)
                if (mark.Renderer != null) mark.Renderer.color = color;
        }

        /// <summary>
        /// Frees the input actions and generated assets. Called by the owner as well as on destroy,
        /// because a model that was never active gets no OnDestroy.
        /// </summary>
        public void Release()
        {
            foreach (var action in actions) action.Dispose();
            actions.Clear();
            foreach (var mark in marks)
                if (mark.Renderer != null) Destroy(mark.Renderer.gameObject);
            marks.Clear();
            if (sprite != null) Destroy(sprite);
            if (disc != null) Destroy(disc);
            if (material != null) Destroy(material);
            animator = null;
        }

        void OnDestroy() { Release(); }

        void Update()
        {
            if (animator == null) return;

            Vector2 axis = stick.ReadValue<Vector2>();
            var input = new ControllerInput
            {
                PrimaryTouched = Down(primaryTouched),
                SecondaryTouched = Down(secondaryTouched),
                ThumbstickTouched = Down(stickTouched),
                ThumbrestTouched = Down(thumbrestTouched),
                TriggerTouched = Down(triggerTouched),
                PrimaryPressed = Down(primary),
                SecondaryPressed = Down(secondary),
                MenuPressed = Down(menu),
                Trigger = trigger.ReadValue<float>(),
                Grip = grip.ReadValue<float>(),
                StickX = axis.x,
                StickY = axis.y
            };
            var pose = ControllerTouchState.Resolve(input, leftHand);
            Current = pose;

            if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                animator.SetFloat(Button1Id, pose.Button1);
                animator.SetFloat(Button2Id, pose.Button2);
                animator.SetFloat(Button3Id, pose.Button3);
                animator.SetFloat(TriggerId, pose.Trigger);
                animator.SetFloat(GripId, pose.Grip);
                animator.SetFloat(JoyXId, pose.JoyX);
                animator.SetFloat(JoyYId, pose.JoyY);
            }

            foreach (var mark in marks)
                if (mark.Renderer != null) mark.Renderer.enabled = (pose.Marks & mark.Control) != 0;
        }

        // A control the device does not have reads as zero.
        static bool Down(InputAction action) { return action.ReadValue<float>() > 0.5f; }

        InputAction Create(string control, string type = "Axis")
        {
            string hand = leftHand ? "{LeftHand}" : "{RightHand}";
            var action = new InputAction(type: InputActionType.Value,
                binding: "<XRController>" + hand + "/" + control, expectedControlType: type);
            action.Enable();
            actions.Add(action);
            return action;
        }

        // ---- Touch marks -----------------------------------------------------------------

        void BuildMarks()
        {
            // Sprites/Default is always in a build and blends alpha correctly over passthrough.
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            material = new Material(shader) { name = "Controller touch mark" };
            disc = SoftDisc();
            sprite = Sprite.Create(disc, new Rect(0f, 0f, DiscPixels, DiscPixels), new Vector2(0.5f, 0.5f),
                DiscPixels / MarkMetres, 0, SpriteMeshType.FullRect);

            // Positions are the tops of the controls, measured from Meta's FBX files, for the left
            // hand; the right model is the mirror image. The thumb rest has no bone, so no mark.
            var up = new Vector3(0f, 0.988f, -0.155f);
            string side = leftHand ? "left" : "right";
            Add(ControllerTouch.Primary, leftHand ? "b_button_x" : "b_button_a",
                new Vector3(0.0049f, 0.0046f, -0.0096f), up);
            Add(ControllerTouch.Secondary, leftHand ? "b_button_y" : "b_button_b",
                new Vector3(0.0155f, 0.0067f, 0.0028f), up);
            Add(ControllerTouch.Thumbstick, side + "_b_thumbstick", new Vector3(-0.0063f, 0.012f, 0.007f), up);
            Add(ControllerTouch.Trigger, side + "_b_trigger_front", new Vector3(0.0131f, -0.0182f, 0.0282f),
                new Vector3(0f, -0.3f, 0.954f));
        }

        void Add(ControllerTouch control, string boneName, Vector3 position, Vector3 normal)
        {
            var bone = FindBone(animator.transform, boneName);
            if (bone == null) return;
            if (!leftHand) position.x = -position.x;

            var space = animator.transform.parent != null ? animator.transform.parent : animator.transform;
            var mark = new GameObject("Touch mark " + control).transform;
            mark.SetPositionAndRotation(space.TransformPoint(position + normal * MarkLift),
                space.rotation * Quaternion.LookRotation(normal));
            // Keeps the world pose, so the mark then rides on the bone as it moves.
            mark.SetParent(bone, true);

            var renderer = mark.gameObject.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = material;
            renderer.sprite = sprite;
            renderer.enabled = false;
            marks.Add(new Mark { Control = control, Renderer = renderer });
        }

        static Transform FindBone(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindBone(child, name);
                if (found != null) return found;
            }
            return null;
        }

        static Texture2D SoftDisc()
        {
            var texture = new Texture2D(DiscPixels, DiscPixels, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[DiscPixels * DiscPixels];
            float half = DiscPixels * 0.5f;
            for (int y = 0; y < DiscPixels; y++)
                for (int x = 0; x < DiscPixels; x++)
                {
                    float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                    // Solid to half the radius, then fading to nothing at the edge.
                    float alpha = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f);
                    pixels[y * DiscPixels + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
