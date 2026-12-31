using Hud.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Hud
{
    /// <summary>
    /// The dot where one interactor's ray lands. Over UI it sits on the interactor's own end point, so
    /// it shows where a press will go; elsewhere on the visor it lies on the glass, fainter. It is never
    /// smoothed on its own.
    /// </summary>
    public sealed class PointerCursor : MonoBehaviour
    {
        const float Lift = 0.001f;
        const int DiscPixels = 64;
        /// <summary>Width of the dark rim as a share of the radius.</summary>
        const float RimShare = 0.12f;
        const float RimAlpha = 0.6f;
        /// <summary>Above every HUD canvas.</summary>
        const int SortingOrder = 100;
        const int RenderQueueOverlay = 4000;

        static Texture2D disc;
        static Mesh quad;

        NearFarInteractor interactor;
        Material material;
        MeshRenderer dot;
        Color color = Color.white;

        public NearFarInteractor Interactor { get { return interactor; } }
        public bool IsHand { get; private set; }
        /// <summary>What it showed this frame.</summary>
        public PointerTarget Target { get; private set; }
        public Vector3 Position { get; private set; }
        public float Diameter { get; private set; }

        /// <summary>A white disc with a dark rim, shared by every dot.</summary>
        public static Texture2D Disc
        {
            get
            {
                if (disc == null) disc = MakeDisc();
                return disc;
            }
        }

        public void Bind(NearFarInteractor source, bool hand)
        {
            interactor = source;
            IsHand = hand;
        }

        public void SetColor(Color accent) { color = accent; }

        void Awake()
        {
            if (quad == null) quad = MakeQuad();
            gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
            dot = gameObject.AddComponent<MeshRenderer>();
            dot.shadowCastingMode = ShadowCastingMode.Off;
            dot.receiveShadows = false;
            dot.sortingOrder = SortingOrder;
            dot.enabled = false;

            // Stock UI shader, always in the build; the visor's own would bend the dot a second time.
            material = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave };
            material.mainTexture = Disc;
            material.renderQueue = RenderQueueOverlay;
            material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            dot.sharedMaterial = material;
        }

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        void LateUpdate() { Refresh(); }

        /// <summary>After the rig has moved the visor (100) and the line has been drawn (101).</summary>
        [BeforeRenderOrder(110)]
        void OnBeforeRender() { Refresh(); }

        void Refresh()
        {
            Vector3 point, normal;
            var target = Find(out point, out normal);
            var viewer = Camera.main;
            if (target == PointerTarget.None || viewer == null)
            {
                Target = PointerTarget.None;
                Diameter = 0f;
                dot.enabled = false;
                return;
            }

            Target = target;
            Position = point;
            Diameter = PointerMath.CursorDiameter(Vector3.Distance(viewer.transform.position, point))
                * PointerMath.PressScale(interactor.uiPressInput.ReadValue());

            normal = normal.normalized;
            if (normal == Vector3.zero) normal = (viewer.transform.position - point).normalized;
            transform.SetPositionAndRotation(point + normal * Lift, Quaternion.LookRotation(-normal));
            transform.localScale = Vector3.one * Diameter;

            var tint = color;
            tint.a *= PointerMath.CursorAlpha(target);
            material.color = tint;
            dot.enabled = true;
        }

        PointerTarget Find(out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            if (interactor == null || !interactor.isActiveAndEnabled) return PointerTarget.None;
            // False whenever the line is hidden, as while the hand pokes or touches something near.
            if (!((ICurveInteractionDataProvider)interactor).isActive) return PointerTarget.None;

            RaycastResult result;
            if (interactor.TryGetCurrentUIRaycastResult(out result))
            {
                if (interactor.TryGetCurveEndPoint(out point) == EndPointType.None) point = result.worldPosition;
                if (interactor.TryGetCurveEndNormal(out normal) == EndPointType.None) normal = result.worldNormal;
                return PointerTarget.Control;
            }

            var origin = interactor.curveOrigin;
            return origin != null && VisorRaycaster.TryGlassHit(origin.position, origin.forward, out point, out normal)
                ? PointerTarget.Glass : PointerTarget.None;
        }

        static Mesh MakeQuad()
        {
            var mesh = new Mesh { name = "Hud Cursor", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        static Texture2D MakeDisc()
        {
            var texture = new Texture2D(DiscPixels, DiscPixels, TextureFormat.RGBA32, true)
            {
                name = "Hud Cursor Disc", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[DiscPixels * DiscPixels];
            var rim = new Color(0f, 0f, 0f, RimAlpha);
            float radius = DiscPixels * 0.5f, inner = radius * (1f - RimShare);
            for (int y = 0; y < DiscPixels; y++)
            {
                for (int x = 0; x < DiscPixels; x++)
                {
                    float from = new Vector2(x + 0.5f - radius, y + 0.5f - radius).magnitude;
                    // Each edge is softened over one pixel.
                    var pixel = Color.Lerp(Color.white, rim, from - inner + 0.5f);
                    pixel.a *= Mathf.Clamp01(radius - from);
                    pixels[y * DiscPixels + x] = pixel;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
