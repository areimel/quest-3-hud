using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Hud.PlayTests
{
    /// <summary>
    /// A simulated camera: one picture of a 3D model on a plain backdrop, rendered at the first Start and
    /// then handed out as <see cref="StillCameraFeed"/> hands out its photo, in two textures used in turn.
    /// The model is a copy; nothing is left in the scene once the picture is taken.
    /// </summary>
    public sealed class RenderedCameraFeed : ICameraFeed
    {
        const int Width = 1280, Height = 960;
        const float VerticalFov = 45f;
        // Shares of the frame the model's bounds may take; a wide model is limited by its width.
        const float FillHeight = 0.55f, FillWidth = 0.7f;
        const float Pitch = 20f, Yaw = 150f; // a little above, three quarters from the front
        const int StageLayer = 29; // unnamed, so nothing else is drawn on it
        const long FrameMs = 200;
        const float CropPadding = 0.15f; // as FramePair crops, which is internal to Hud.Runtime
        const int CropMaxSide = 512;
        static readonly Vector3 StagePosition = new Vector3(0f, -500f, 0f);

        readonly GameObject model;
        readonly Texture fallbackBaseMap;
        readonly Func<bool> detectorIdle;
        readonly Texture2D[] frames = new Texture2D[2];
        readonly List<Material> materials = new List<Material>();
        Texture2D picture;
        int current;
        bool running;
        long lastSwapMs;

        /// <param name="model">A prefab or scene object; the feed photographs its own copy.</param>
        /// <param name="detectorIdle">A new frame is only offered while this is true.</param>
        /// <param name="fallbackBaseMap">Used if no material of the model has a colour texture.</param>
        public RenderedCameraFeed(GameObject model, Func<bool> detectorIdle, Texture fallbackBaseMap = null)
        {
            this.model = model;
            this.detectorIdle = detectorIdle;
            this.fallbackBaseMap = fallbackBaseMap;
        }

        public bool IsReady { get; private set; }

        public string Problem { get; private set; }

        public Texture Frame { get { return picture == null ? null : frames[current]; } }

        public CameraView View
        {
            get
            {
                float halfTangent = Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad) * Width / Height;
                return new CameraView(2f * Mathf.Atan(halfTangent) * Mathf.Rad2Deg, VerticalFov);
            }
        }

        public void Start()
        {
            Problem = null;
            IsReady = false;
            running = true;
            if (picture != null) return;

            picture = Render();
            if (picture == null) return;
            Color32[] pixels = picture.GetPixels32();
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                frames[i].SetPixels32(pixels);
                frames[i].Apply(false);
            }
        }

        public void Stop()
        {
            running = false;
            IsReady = false;
        }

        public void Tick(HudTime now)
        {
            if (!running || picture == null) return;
            if (IsReady && (now.UtcMs - lastSwapMs < FrameMs || !detectorIdle())) return;

            // Both textures hold the picture, so a swap is a new frame.
            current = 1 - current;
            lastSwapMs = now.UtcMs;
            IsReady = true;
        }

        /// <summary>The rendered picture as a PNG; null before Start.</summary>
        public byte[] Png()
        {
            return picture == null ? null : picture.EncodeToPNG();
        }

        public Texture2D Crop(Detection box)
        {
            if (picture == null) return null;
            float halfWidth = box.Width * (0.5f + CropPadding), halfHeight = box.Height * (0.5f + CropPadding);
            float left = Mathf.Clamp01(box.X - halfWidth), right = Mathf.Clamp01(box.X + halfWidth);
            float top = Mathf.Clamp01(box.Y - halfHeight), bottom = Mathf.Clamp01(box.Y + halfHeight);
            float width = (right - left) * Width, height = (bottom - top) * Height;
            if (!(width > 0f && height > 0f)) return null;

            float shrink = Mathf.Min(1f, CropMaxSide / Mathf.Max(width, height));
            var crop = new Texture2D(Mathf.Max(1, Mathf.RoundToInt(width * shrink)),
                Mathf.Max(1, Mathf.RoundToInt(height * shrink)), TextureFormat.RGB24, false);
            var pixels = new Color[crop.width * crop.height];
            for (int y = 0; y < crop.height; y++)
            {
                // Boxes are y down and texture coordinates y up.
                float v = 1f - bottom + (bottom - top) * (y + 0.5f) / crop.height;
                for (int x = 0; x < crop.width; x++)
                    pixels[y * crop.width + x] = picture.GetPixelBilinear(left + (right - left) * (x + 0.5f) / crop.width, v);
            }
            crop.SetPixels(pixels);
            crop.Apply(false);
            return crop;
        }

        public void Dispose()
        {
            Stop();
            for (int i = 0; i < frames.Length; i++)
            {
                if (frames[i] != null) Object.Destroy(frames[i]);
                frames[i] = null;
            }
            if (picture != null) Object.Destroy(picture);
            picture = null;
        }

        Texture2D Render()
        {
            var stage = new GameObject("Rendered camera stage");
            stage.transform.position = StagePosition;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);

            var previousActive = RenderTexture.active;
            var ambientMode = RenderSettings.ambientMode;
            var ambientLight = RenderSettings.ambientLight;
            bool fog = RenderSettings.fog;
#if UNITY_EDITOR
            // Otherwise a shader still compiling is drawn as a flat placeholder.
            bool asynchronous = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            try
            {
                var copy = Object.Instantiate(model, stage.transform);
                copy.SetActive(true);
                foreach (var part in copy.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = StageLayer;
                foreach (var extra in copy.GetComponentsInChildren<Camera>(true)) extra.enabled = false;
                foreach (var extra in copy.GetComponentsInChildren<Light>(true)) extra.enabled = false;

                var renderers = copy.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Problem = "The model has nothing to draw.";
                    return null;
                }
                Dress(renderers);

                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.5f, 1f);
                RenderSettings.fog = false;
                AddLight(stage.transform, Quaternion.Euler(40f, Yaw - 30f, 0f), 1.2f);
                AddLight(stage.transform, Quaternion.Euler(15f, Yaw + 55f, 0f), 0.5f);

                var camera = Aim(stage.transform, renderers);
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = null;

                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
                image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
                image.Apply(false);
                return image;
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambientLight;
                RenderSettings.fog = fog;
#if UNITY_EDITOR
                UnityEditor.ShaderUtil.allowAsyncCompilation = asynchronous;
#endif
                // Destroy waits for the end of the frame, so hide the stage now.
                stage.SetActive(false);
                Object.Destroy(stage);
                foreach (var material in materials) Object.Destroy(material);
                materials.Clear();
                target.Release();
                Object.Destroy(target);
            }
        }

        static void AddLight(Transform stage, Quaternion rotation, float intensity)
        {
            var go = new GameObject("Stage light") { layer = StageLayer };
            go.transform.SetParent(stage, false);
            go.transform.rotation = rotation;
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = intensity;
            light.cullingMask = 1 << StageLayer;
        }

        /// <summary>A camera far enough back that every corner of the model's bounds is inside the fill shares.</summary>
        static Camera Aim(Transform stage, Renderer[] renderers)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            float tanV = Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * Width / Height;
            float distance = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 seen = Quaternion.Inverse(rotation) * corner;
                distance = Mathf.Max(distance, Mathf.Abs(seen.y) / (FillHeight * tanV) - seen.z,
                    Mathf.Abs(seen.x) / (FillWidth * tanH) - seen.z);
            }

            var go = new GameObject("Stage camera");
            go.transform.SetParent(stage, false);
            go.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            camera.cullingMask = 1 << StageLayer;
            camera.fieldOfView = VerticalFov;
            camera.aspect = (float)Width / Height;
            camera.nearClipPlane = distance * 0.02f;
            camera.farClipPlane = distance + bounds.size.magnitude * 2f;
            return camera;
        }

        /// <summary>
        /// Swaps materials URP cannot draw for URP Lit ones, and gives an untextured model the fallback
        /// texture. The model's own materials are never changed.
        /// </summary>
        void Dress(Renderer[] renderers)
        {
            bool textured = false;
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                    textured |= BaseMap(material) != null;

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Universal Render Pipeline/Simple Lit");

            foreach (var renderer in renderers)
            {
                var worn = renderer.sharedMaterials;
                for (int i = 0; i < worn.Length; i++)
                {
                    Material old = worn[i];
                    bool drawable = old != null && old.shader != null && old.shader.isSupported
                        && (old.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal)
                            || old.shader.name.StartsWith("Shader Graphs/", StringComparison.Ordinal));
                    bool needsMap = !textured && fallbackBaseMap != null;
                    if (drawable && !needsMap) continue;
                    if (lit == null) continue;

                    var material = new Material(lit);
                    materials.Add(material);
                    Texture map = needsMap ? fallbackBaseMap : BaseMap(old);
                    material.SetTexture("_BaseMap", map);
                    Color colour = Color.white;
                    if (old != null && old.HasProperty("_BaseColor")) colour = old.GetColor("_BaseColor");
                    else if (old != null && old.HasProperty("_Color")) colour = old.GetColor("_Color");
                    material.SetColor("_BaseColor", colour);
                    material.SetFloat("_Smoothness", 0.25f);
                    worn[i] = material;
                }
                renderer.sharedMaterials = worn;
            }
        }

        static Texture BaseMap(Material material)
        {
            if (material == null) return null;
            if (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null)
                return material.GetTexture("_BaseMap");
            return material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        }
    }
}
