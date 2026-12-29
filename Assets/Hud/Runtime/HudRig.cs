using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The HUD's body in the world: one small world-space canvas per slot, all lying flat on one plane
    /// that the visor shaders bend around the wearer, plus the follow behaviour (lazy, locked or
    /// room-pinned).
    /// </summary>
    public sealed class HudRig : MonoBehaviour
    {
        /// <summary>Pitch of the centre zone used for brief alerts, in degrees.</summary>
        public const float CentreZonePitch = -8f;
        const float PositionEaseSeconds = 0.12f;
        /// <summary>Longest wait for head tracking before showing the HUD anyway.</summary>
        const float TrackingWaitSeconds = 8f;
        const float DefaultCurveRadius = 0.8f;

        /// <summary>A canvas and its place on the visor plane, in rig units before the HUD scale.</summary>
        struct PlacedCanvas
        {
            public RectTransform Rect;
            public Vector2 Position;
            public float Depth;
        }

        readonly Dictionary<SlotId, RectTransform> slots = new Dictionary<SlotId, RectTransform>();
        readonly List<PlacedCanvas> canvases = new List<PlacedCanvas>();
        Transform visor;
        Camera eventCamera;
        readonly FollowState followState = new FollowState();
        FollowSettings settings = new FollowSettings();
        Transform head;
        bool placed;

        public RectTransform CentreZone { get; private set; }

        public RectTransform Slot(SlotId id) { return slots[id]; }

        /// <summary>Radius of the curved visor in rig units; smaller curves more.</summary>
        public float CurveRadius { get; set; } = DefaultCurveRadius;

        public void Build()
        {
            // The surface frame: origin at the visor's apex, tilted down along the centre line.
            visor = new GameObject("Visor").transform;
            visor.gameObject.layer = gameObject.layer;
            visor.SetParent(transform, false);
            visor.localRotation = Quaternion.Euler(-VisorSurface.CentreLinePitchDegrees, 0f, 0f);
            visor.localPosition = visor.localRotation * Vector3.forward * SlotLayout.ReferenceDistance;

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
            foreach (var canvas in canvases) Place(canvas);
            Recentre();
        }

        /// <summary>Puts the HUD directly in front of the wearer.</summary>
        public void Recentre()
        {
            placed = false;
            followState.Initialised = false;
        }

        /// <summary>
        /// Adds a world-space canvas that moves with the HUD. Angles are from the rig's forward axis;
        /// <paramref name="depth"/> below 1 brings it nearer than the widgets so it draws in front and
        /// takes the controller ray first (used by edit mode and the settings panel).
        /// </summary>
        public RectTransform AddCanvas(string name, float yaw, float pitch, Vector2 size, float depth = 1f, int sortingOrder = 0)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(VisorRaycaster), typeof(CanvasGroup));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(visor, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f;
            scaler.referencePixelsPerUnit = 100f;

            rt.sizeDelta = size;
            var placement = new PlacedCanvas
            {
                Rect = rt,
                Position = new Vector2(yaw, pitch - VisorSurface.CentreLinePitchDegrees)
                    * (VisorSurface.UnitsPerDegree * Ui.MetresPerUnit),
                Depth = (depth - 1f) * SlotLayout.ReferenceDistance
            };
            Place(placement);
            canvas.sortingOrder = sortingOrder;
            canvas.worldCamera = eventCamera;
            canvases.Add(placement);
            return rt;
        }

        /// <summary>Scaling moves canvases as well as resizing them, so the layout grows as a whole.</summary>
        void Place(PlacedCanvas canvas)
        {
            Vector2 position = canvas.Position * settings.Scale;
            canvas.Rect.localPosition = new Vector3(position.x, position.y, canvas.Depth);
            canvas.Rect.localRotation = Quaternion.identity;
            canvas.Rect.localScale = Vector3.one * (Ui.MetresPerUnit * settings.Scale);
        }

        /// <summary>Holds the HUD still, so aiming at a slot in edit mode does not make it move away.</summary>
        public bool Frozen { get; set; }

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        void LateUpdate()
        {
            Follow();
            PublishSurface();
        }

        /// <summary>
        /// Tells the shaders and the ray-caster where the visor is. Must run after every change of
        /// pose, or the HUD is bent around where the visor used to be.
        /// </summary>
        void PublishSurface()
        {
            // While hidden the rig has zero scale, which has no usable inverse.
            if (!placed) return;
            float radius = VisorMaterials.Available ? CurveRadius : 0f;
            Matrix4x4 worldToSurface = visor.worldToLocalMatrix, surfaceToWorld = visor.localToWorldMatrix;
            VisorMaterials.SetGlobals(worldToSurface, surfaceToWorld, radius);
            VisorRaycaster.SetSurface(worldToSurface, surfaceToWorld, radius);
        }

        void Follow()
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
            PublishSurface();
        }
    }
}
