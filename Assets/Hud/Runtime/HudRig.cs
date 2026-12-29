using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Hud
{
    /// <summary>
    /// The HUD's body in the world: one small world-space canvas per slot, arranged on a curve around
    /// the wearer, plus the follow behaviour (lazy, locked or room-pinned).
    /// </summary>
    public sealed class HudRig : MonoBehaviour
    {
        /// <summary>Pitch of the centre zone used for brief alerts, in degrees.</summary>
        public const float CentreZonePitch = -8f;
        const float PositionEaseSeconds = 0.12f;
        /// <summary>Longest wait for head tracking before showing the HUD anyway.</summary>
        const float TrackingWaitSeconds = 8f;

        readonly Dictionary<SlotId, RectTransform> slots = new Dictionary<SlotId, RectTransform>();
        readonly List<RectTransform> canvases = new List<RectTransform>();
        Camera eventCamera;
        readonly FollowState followState = new FollowState();
        FollowSettings settings = new FollowSettings();
        Transform head;
        bool placed;

        public RectTransform CentreZone { get; private set; }

        public RectTransform Slot(SlotId id) { return slots[id]; }

        public void Build()
        {
            foreach (var spec in SlotLayout.All)
            {
                var size = new Vector2(spec.WidthAt(SlotLayout.ReferenceDistance), spec.HeightAt(SlotLayout.ReferenceDistance)) / Ui.MetresPerUnit;
                slots[spec.Id] = AddCanvas("Slot " + spec.Id, spec.YawDegrees, spec.PitchDegrees, size);
            }
            CentreZone = AddCanvas("Centre zone", 0f, CentreZonePitch, new Vector2(300f, 90f), 0.9f, 30);
        }

        /// <summary>Size of a slot's canvas in canvas units.</summary>
        public Vector2 SlotSizeUnits(SlotId id) { return slots[id].sizeDelta; }

        public void Apply(FollowSettings follow)
        {
            settings = follow;
            if (placed) transform.localScale = Vector3.one * follow.Distance;
            float canvasScale = Ui.MetresPerUnit * follow.Scale;
            foreach (var canvas in canvases) canvas.localScale = Vector3.one * canvasScale;
            Recentre();
        }

        /// <summary>Puts the HUD directly in front of the wearer.</summary>
        public void Recentre()
        {
            placed = false;
            followState.Initialised = false;
        }

        /// <summary>
        /// Adds a world-space canvas that moves with the HUD. Angles are from the HUD centre line;
        /// <paramref name="depth"/> below 1 brings it nearer than the widgets so it draws in front and
        /// takes the controller ray first (used by edit mode and the settings panel).
        /// </summary>
        public RectTransform AddCanvas(string name, float yaw, float pitch, Vector2 size, float depth = 1f, int sortingOrder = 0)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(TrackedDeviceGraphicRaycaster), typeof(CanvasGroup));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f;
            scaler.referencePixelsPerUnit = 100f;

            float x, y, z;
            SlotLayout.Direction(yaw, pitch, out x, out y, out z);
            var direction = new Vector3(x, y, z);
            rt.localPosition = direction * (SlotLayout.ReferenceDistance * depth);
            rt.localRotation = Quaternion.LookRotation(direction, Vector3.up);
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * (Ui.MetresPerUnit * settings.Scale);
            canvas.sortingOrder = sortingOrder;
            canvas.worldCamera = eventCamera;
            canvases.Add(rt);
            return rt;
        }

        /// <summary>Holds the HUD still, so aiming at a slot in edit mode does not make it move away.</summary>
        public bool Frozen { get; set; }

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        void LateUpdate()
        {
            if (head == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                head = cam.transform;
                eventCamera = cam;
                foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.worldCamera = cam;
            }

            if (!placed)
            {
                // Stay hidden until the headset reports a real pose, or the HUD would be placed at the
                // rig origin (possibly on the floor) and a room-pinned profile would stay there.
                if (!HeadPose.IsTracked() && Time.realtimeSinceStartup < TrackingWaitSeconds)
                {
                    transform.localScale = Vector3.zero;
                    return;
                }
                transform.localScale = Vector3.one * settings.Distance;
                FollowMath.Snap(followState, HeadPose.Yaw(head), settings.Mode == FollowMode.Lazy ? HeadPose.Pitch(head) : 0f);
                transform.SetPositionAndRotation(head.position, FollowRotation());
                placed = true;
                return;
            }
            if (Frozen) return;

            float dt = Time.unscaledDeltaTime;
            switch (settings.Mode)
            {
                case FollowMode.Locked:
                    transform.SetPositionAndRotation(head.position, head.rotation);
                    break;

                case FollowMode.RoomPinned:
                    break;

                default:
                    FollowMath.StepLazyYaw(followState, HeadPose.Yaw(head), settings, dt);
                    FollowMath.StepLazyPitch(followState, HeadPose.Pitch(head), settings, dt);
                    Vector3 position = Vector3.Lerp(transform.position, head.position, FollowMath.EaseFraction(PositionEaseSeconds, dt));
                    transform.SetPositionAndRotation(position, FollowRotation());
                    break;
            }
        }

        Quaternion FollowRotation()
        {
            if (settings.Mode == FollowMode.Locked) return head.rotation;
            return Quaternion.Euler(-followState.PitchDegrees, followState.YawDegrees, 0f);
        }

        /// <summary>
        /// The camera pose is refreshed once more just before rendering. A locked HUD must follow that
        /// final pose or it visibly shimmers against the view.
        /// </summary>
        [BeforeRenderOrder(100)]
        void OnBeforeRender()
        {
            if (placed && !Frozen && head != null && settings.Mode == FollowMode.Locked)
                transform.SetPositionAndRotation(head.position, head.rotation);
        }
    }
}
