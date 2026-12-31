using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Hud
{
    /// <summary>
    /// The HUD's body in the world. One world-space canvas per section lies flat on the visor plane,
    /// which the visor shaders bend around the wearer; <see cref="HudFollow"/> moves it with the head.
    /// The centre has a second, unbent layer that is always rigidly locked to the head.
    /// </summary>
    public sealed class HudRig : MonoBehaviour
    {
        /// <summary>How far the frame canvas reaches past the outermost sections, in canvas units.</summary>
        const float FrameMargin = 40f;
        const int FrameSortingOrder = -10;
        const int CentreSortingOrder = 40;
        const int ToolLayerSortingOrder = 5;
        const int ToolPanelSortingOrder = 25;
        /// <summary>The tool panel's distance as a share of the centre zone's, so that its ray wins over the visor.</summary>
        const float ToolPanelDepth = 0.9f;
        /// <summary>The width and height of the tool panel, which its panels may fill.</summary>
        public const float ToolPanelSize = 360f;

        struct PlacedCanvas
        {
            public RectTransform Transform;
            public FlatRect Rect;
            /// <summary>Offset from the glass in rig units; negative is nearer the wearer.</summary>
            public float Depth;
        }

        readonly Dictionary<SectionId, RectTransform> sections = new Dictionary<SectionId, RectTransform>();
        readonly List<PlacedCanvas> canvases = new List<PlacedCanvas>();
        readonly HudFollow follow = new HudFollow();
        FollowSettings settings = new FollowSettings();
        Transform visor, centre, head;
        Camera eventCamera;
        float curveRadius = VisorSettings.DefaultCurveRadius;
        float maxScale = SectionLayout.MaxScale(VisorSettings.DefaultCurveRadius);

        /// <summary>The flat, head-locked canvas for alerts and emergencies.</summary>
        public RectTransform CentreZone { get; private set; }

        /// <summary>
        /// Flat and head-locked, for what a visor mode draws over the room. Ignores the size setting, so
        /// its angles stay true. Never catches the ray.
        /// </summary>
        public RectTransform ToolLayer { get; private set; }

        /// <summary>
        /// Flat and head-locked, for a visor mode's panels. Catches the ray, and looks the same size and
        /// direction as <see cref="CentreZone"/> from a little nearer.
        /// </summary>
        public RectTransform ToolPanel { get; private set; }

        /// <summary>Covers the whole visor, behind the sections. Never catches the ray.</summary>
        public RectTransform Frame { get; private set; }

        /// <summary>The visor's glass, rim and motes, head-locked like the centre layer.</summary>
        public VisorGlass Glass { get; private set; }

        public RectTransform Section(SectionId id) { return sections[id]; }

        /// <summary>Radius of the curved visor in rig units; smaller curves more.</summary>
        public float CurveRadius
        {
            get { return curveRadius; }
            set
            {
                if (Mathf.Approximately(curveRadius, value)) return;
                curveRadius = value;
                maxScale = SectionLayout.MaxScale(value);
                Arrange();
            }
        }

        public bool Frozen { get { return follow.Frozen; } set { follow.Frozen = value; } }
        public bool HoldSway { get { return follow.HoldSway; } set { follow.HoldSway = value; } }
        public bool SwayEnabled { get { return follow.SwayEnabled; } set { follow.SwayEnabled = value; } }

        public void Build()
        {
            // The surface frame: origin at the visor's apex, tilted down along the centre line.
            visor = NewTransform("Visor", transform);
            visor.localRotation = Quaternion.Euler(-VisorSurface.CentreLinePitchDegrees, 0f, 0f);
            visor.localPosition = visor.localRotation * Vector3.forward;

            // Beside the rig rather than under it, so that it never inherits sway or lag.
            centre = NewTransform("Centre", transform.parent);

            Frame = AddCanvas("Frame", SectionLayout.Bounds(FrameMargin), sortingOrder: FrameSortingOrder);
            Frame.GetComponent<BaseRaycaster>().enabled = false;
            foreach (var spec in SectionLayout.All) sections[spec.Id] = AddCanvas("Section " + spec.Id, spec.Rect);

            var centreRect = SectionLayout.Get(SectionId.Centre).Rect;
            CentreZone = NewCanvas("Centre zone", centre, centreRect, CentreSortingOrder, false);

            ToolLayer = NewCanvas("Tool layer", centre, new FlatRect(0f, 0f, ToolPlane.Width, ToolPlane.Height),
                ToolLayerSortingOrder, false);
            ToolLayer.GetComponent<BaseRaycaster>().enabled = false;
            var toolRotation = Quaternion.Euler(-ToolPlane.PitchDegrees, 0f, 0f);
            ToolLayer.localRotation = toolRotation;
            ToolLayer.localPosition = toolRotation * Vector3.forward;
            ToolLayer.localScale = Vector3.one * Ui.MetresPerUnit;
            ToolPanel = NewCanvas("Tool panel", centre, new FlatRect(0f, 0f, ToolPanelSize, ToolPanelSize),
                ToolPanelSortingOrder, false);
            Glass = VisorGlass.Build(centre, gameObject.layer);

            PlaceCentreZone();
        }

        /// <summary>Takes new follow settings and re-arranges. Re-centres only if the mode changed.</summary>
        public void Apply(FollowSettings followSettings)
        {
            settings = followSettings;
            follow.Apply(followSettings);
            Arrange();
        }

        /// <summary>Puts the HUD directly in front of the wearer.</summary>
        public void Recentre() { follow.Recentre(); }

        /// <summary>
        /// Adds a world-space canvas over a rectangle of the visor plane. <paramref name="depth"/> below
        /// 1 brings it nearer than the widgets, so it draws in front. Fill a canvas that is not
        /// <paramref name="bent"/> with an unbent UI kit, or the ray will miss what is drawn.
        /// </summary>
        public RectTransform AddCanvas(string name, FlatRect rect, float depth = 1f, int sortingOrder = 0, bool bent = true)
        {
            var placement = new PlacedCanvas
            {
                Transform = NewCanvas(name, visor, rect, sortingOrder, bent),
                Rect = rect,
                Depth = depth - 1f
            };
            canvases.Add(placement);
            Place(placement);
            return placement.Transform;
        }

        // ---- Building --------------------------------------------------------------------

        Transform NewTransform(string name, Transform parent)
        {
            var created = new GameObject(name).transform;
            created.gameObject.layer = gameObject.layer;
            created.SetParent(parent, false);
            return created;
        }

        RectTransform NewCanvas(string name, Transform parent, FlatRect rect, int sortingOrder, bool bent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                bent ? typeof(VisorRaycaster) : typeof(TrackedDeviceGraphicRaycaster), typeof(CanvasGroup));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f;
            scaler.referencePixelsPerUnit = 100f;

            rt.sizeDelta = new Vector2(rect.Width, rect.Height);
            canvas.sortingOrder = sortingOrder;
            canvas.worldCamera = eventCamera;
            return rt;
        }

        // ---- Arranging -------------------------------------------------------------------

        /// <summary>The size setting, held back so that no section leaves the comfortable field of view.</summary>
        float Scale { get { return Mathf.Min(settings.Scale, maxScale); } }

        void Arrange()
        {
            foreach (var canvas in canvases) Place(canvas);
            if (CentreZone != null) PlaceCentreZone();
            ApplyDistance();
            PublishSurface();
        }

        /// <summary>Scaling moves canvases as well as resizing them, so the layout grows as a whole.</summary>
        void Place(PlacedCanvas canvas)
        {
            float unit = Ui.MetresPerUnit * Scale;
            canvas.Transform.localPosition = new Vector3(canvas.Rect.X * unit, canvas.Rect.Y * unit, canvas.Depth);
            canvas.Transform.localRotation = Quaternion.identity;
            canvas.Transform.localScale = Vector3.one * unit;
        }

        /// <summary>Faces the eye from where the centre section appears on the curved visor.</summary>
        void PlaceCentreZone()
        {
            var rect = SectionLayout.Get(SectionId.Centre).Rect;
            float u = rect.X * Scale, v = rect.Y * Scale, yaw, pitch;
            VisorSurface.EyeAngles(u, v, curveRadius, out yaw, out pitch);
            // The eye is one rig unit behind the visor's apex.
            float distance = (VisorSurface.Bend(u, v, 0f, curveRadius) + System.Numerics.Vector3.UnitZ).Length();
            var rotation = Quaternion.Euler(-pitch, yaw, 0f);
            CentreZone.localRotation = rotation;
            CentreZone.localPosition = rotation * Vector3.forward * distance;
            CentreZone.localScale = Vector3.one * (Ui.MetresPerUnit * Scale);

            ToolPanel.localRotation = rotation;
            ToolPanel.localPosition = CentreZone.localPosition * ToolPanelDepth;
            ToolPanel.localScale = CentreZone.localScale * ToolPanelDepth;
        }

        /// <summary>Everything is hidden until the HUD has been placed in front of a tracked head.</summary>
        void ApplyDistance()
        {
            var scale = follow.Placed ? Vector3.one * settings.Distance : Vector3.zero;
            transform.localScale = scale;
            if (centre != null) centre.localScale = scale;

            // TextMeshPro only re-derives its edge sharpness after a large change of scale, so a small
            // step of distance or size would leave text soft until the next rebuild.
            float textScale = scale.x * Scale;
            if (Mathf.Approximately(textScale, sharpAtScale) || textScale <= 0f) return;
            sharpAtScale = textScale;
            Resharpen(transform);
            if (centre != null) Resharpen(centre);
        }

        static void Resharpen(Transform root)
        {
            root.GetComponentsInChildren(false, Labels);
            for (int i = 0; i < Labels.Count; i++) Labels[i].ForceMeshUpdate();
            Labels.Clear();
        }

        static readonly System.Collections.Generic.List<TMPro.TMP_Text> Labels = new System.Collections.Generic.List<TMPro.TMP_Text>();
        const float SwayReleaseSeconds = 0.15f;
        float sharpAtScale, swayHeldAt = -1f;

        // ---- Following -------------------------------------------------------------------

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        void OnApplicationPause(bool paused)
        {
            if (!paused) follow.ResetSway();
        }

        void LateUpdate()
        {
            if (!FindHead()) return;
            // A swaying button is hard to press, so the visor holds still while a ray is on it.
            // The hold outlasts the ray by a moment, so sweeping along a row of buttons is one hold.
            if (Time.frameCount - VisorRaycaster.LastHitFrame <= 1) swayHeldAt = Time.unscaledTime;
            follow.HoldSway = Time.unscaledTime - swayHeldAt < SwayReleaseSeconds;
            follow.Step(transform, head, Time.unscaledDeltaTime);
            ApplyDistance();
            centre.SetPositionAndRotation(head.position, head.rotation);
            PublishSurface();
            Glass.Tick(Time.unscaledDeltaTime);
        }

        [BeforeRenderOrder(100)]
        void OnBeforeRender()
        {
            if (head == null || centre == null) return;
            follow.Refresh(transform, head);
            centre.SetPositionAndRotation(head.position, head.rotation);
            PublishSurface();
        }

        bool FindHead()
        {
            if (head != null) return true;
            var cam = Camera.main;
            if (cam == null) return false;
            head = cam.transform;
            eventCamera = cam;
            foreach (var canvas in canvases) canvas.Transform.GetComponent<Canvas>().worldCamera = cam;
            CentreZone.GetComponent<Canvas>().worldCamera = cam;
            ToolLayer.GetComponent<Canvas>().worldCamera = cam;
            ToolPanel.GetComponent<Canvas>().worldCamera = cam;
            return true;
        }

        /// <summary>
        /// Tells the shaders and the ray-caster where the visor is. Must run after every change of
        /// pose, or the HUD is bent around where the visor used to be.
        /// </summary>
        void PublishSurface()
        {
            // While hidden the rig has zero scale, which has no usable inverse.
            if (!follow.Placed || visor == null) return;
            float radius = VisorMaterials.Available ? curveRadius : 0f;
            Matrix4x4 worldToSurface = visor.worldToLocalMatrix, surfaceToWorld = visor.localToWorldMatrix;
            VisorMaterials.SetGlobals(worldToSurface, surfaceToWorld, radius);
            VisorRaycaster.SetSurface(worldToSurface, surfaceToWorld, radius);
        }
    }
}
