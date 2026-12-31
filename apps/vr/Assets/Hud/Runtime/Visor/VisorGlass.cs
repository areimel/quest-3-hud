using Hud.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hud
{
    /// <summary>
    /// The helmet visor the wearer looks through: tinted glass with an edge vignette, a rim, smudges,
    /// and motes with sparks on events. Plain meshes under the head-locked layer rather than a canvas,
    /// so it stays on the head when the HUD is pinned to the room, and no ray can hit it.
    /// If its shader cannot be used it draws nothing.
    /// </summary>
    public sealed class VisorGlass : MonoBehaviour
    {
        const string ShaderPath = "hud/shaders/HudVisorGlass";
        /// <summary>Behind every HUD canvas; the lowest of those is the frame, at -10.</summary>
        const int GlassSortingOrder = -30, MoteSortingOrder = -29;
        const int Quads = MoteField.MaxMotes + MoteField.MaxSparks;
        const int SmudgeSize = 256;

        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int SmudgeColorId = Shader.PropertyToID("_SmudgeColor");
        static readonly int MaskId = Shader.PropertyToID("_Mask");

        static Texture2D smudge;
        static bool warned;

        readonly GlassMesh builder = new GlassMesh();
        readonly MoteField field = new MoteField(20261230);
        readonly Vector3[] motePositions = new Vector3[Quads * 4];
        readonly Color[] moteColors = new Color[Quads * 4];

        Mesh glassMesh, moteMesh;
        Material glassMaterial, moteMaterial;
        MeshRenderer glassRenderer, moteRenderer;
        Color moteLight, sparkLight;

        /// <summary>Adds the glass under <paramref name="centre"/>. It shows nothing until <see cref="Apply"/>.</summary>
        public static VisorGlass Build(Transform centre, int layer)
        {
            var go = new GameObject("Visor glass") { layer = layer };
            go.transform.SetParent(centre, false);
            var glass = go.AddComponent<VisorGlass>();
            glass.Create();
            return glass;
        }

        /// <summary>Takes the theme's glass at the strengths of <paramref name="dials"/>.</summary>
        public void Apply(ThemeTokens theme, EffectDials dials, float brightness)
        {
            if (glassRenderer == null || theme == null || dials == null) return;
            brightness = Mathf.Clamp(brightness, 0.3f, 1f);
            // Brightness dims the light the glass adds, as in the rest of the HUD, not its darkening.
            var tint = Hud.Ui.ToColor(theme.GlassTint, Color.cyan, brightness).linear;
            var primary = Hud.Ui.ToColor(theme.Primary, Color.cyan, brightness).linear;

            var look = new GlassLook
            {
                Tint = Light(tint, dials.GlassOpacity, dials.GlassOpacity),
                Vignette = dials.GlassVignette,
                Glass = dials.GlassOpacity > 0f || dials.GlassVignette > 0f || dials.GlassSmudge > 0f,
                Rim = dials.Rim,
                Plate = Light(tint, 0.03f, 0.75f),
                Line = dials.Rim == HelmetRim.Heavy ? Light(primary, 0.45f, 0.3f) : Light(primary, 0.25f, 0.1f),
            };

            glassRenderer.enabled = look.Glass || look.Rim != HelmetRim.None;
            if (glassRenderer.enabled)
            {
                builder.Build(glassMesh, look);
                glassMaterial.SetVector(SmudgeColorId, Light(tint, dials.GlassSmudge, 0f));
            }

            moteLight = tint * 0.35f;
            sparkLight = primary * 0.9f;
            field.SetCount(dials.Motes);
            DrawMotes();
        }

        /// <summary>Moves the motes and sparks on by <paramref name="dt"/> seconds.</summary>
        public void Tick(float dt)
        {
            if (moteRenderer == null || field.Count + field.SparkCount == 0) return;
            field.Step(dt);
            DrawMotes();
        }

        /// <summary>A colour as light premultiplied into the glass, covering <paramref name="alpha"/> of the room.</summary>
        static Color Light(Color linear, float strength, float alpha)
        {
            return new Color(linear.r * strength, linear.g * strength, linear.b * strength, alpha);
        }

        // ---- Building --------------------------------------------------------------------

        void Create()
        {
            var shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported)
            {
                if (!warned) Debug.LogWarning("[HUD] The visor glass shader is missing or does not compile; no glass is drawn.");
                warned = true;
                return;
            }

            if (smudge == null) smudge = NewSmudge();
            glassMaterial = new Material(shader) { name = "Hud Visor Glass", hideFlags = HideFlags.HideAndDontSave };
            glassMaterial.SetTexture(MainTexId, smudge);
            moteMaterial = new Material(shader) { name = "Hud Visor Motes", hideFlags = HideFlags.HideAndDontSave };
            moteMaterial.SetFloat(MaskId, 1f);

            glassMesh = NewMesh("Visor glass");
            moteMesh = NewMoteMesh();
            glassRenderer = NewRenderer("Glass", glassMesh, glassMaterial, GlassSortingOrder);
            moteRenderer = NewRenderer("Motes", moteMesh, moteMaterial, MoteSortingOrder);

            VisorEffects.Kicked += OnKicked;
        }

        void OnDestroy()
        {
            VisorEffects.Kicked -= OnKicked;
            if (glassMesh != null) Destroy(glassMesh);
            if (moteMesh != null) Destroy(moteMesh);
            if (glassMaterial != null) Destroy(glassMaterial);
            if (moteMaterial != null) Destroy(moteMaterial);
        }

        void OnKicked(float strength)
        {
            // A count of zero means the wearer or the theme wants no specks, sparks included.
            if (field.Count > 0) field.Spark(strength);
        }

        static Mesh NewMesh(string name) { return new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave }; }

        MeshRenderer NewRenderer(string name, Mesh mesh, Material material, int sortingOrder)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.enabled = false;
            return renderer;
        }

        // ---- Motes -----------------------------------------------------------------------

        /// <summary>A quad for every mote and spark there can be; unused ones have no size.</summary>
        Mesh NewMoteMesh()
        {
            var mesh = NewMesh("Visor motes");
            mesh.MarkDynamic();

            var uvs = new Vector2[Quads * 4];
            var indices = new int[Quads * 6];
            for (int i = 0; i < Quads; i++)
            {
                int v = i * 4, t = i * 6;
                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(0f, 1f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(1f, 0f);
                indices[t] = v; indices[t + 1] = v + 1; indices[t + 2] = v + 2;
                indices[t + 3] = v; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            mesh.vertices = motePositions;
            mesh.uv = uvs;
            mesh.colors = moteColors;
            mesh.triangles = indices;
            // Fixed, so that moving the quads costs no recalculation.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            return mesh;
        }

        void DrawMotes()
        {
            int motes = field.Count, sparks = field.SparkCount;
            moteRenderer.enabled = motes + sparks > 0;
            if (!moteRenderer.enabled) return;

            for (int i = 0; i < motes; i++) Quad(i, field.GetMote(i), moteLight, 0.12f);
            for (int i = 0; i < sparks; i++) Quad(motes + i, field.GetSpark(i), sparkLight, 0.2f);
            for (int v = (motes + sparks) * 4; v < motePositions.Length; v++)
            {
                motePositions[v] = Vector3.zero;
                moteColors[v] = Color.clear;
            }
            moteMesh.SetVertices(motePositions, 0, motePositions.Length, MeshUpdateFlags.DontRecalculateBounds);
            moteMesh.SetColors(moteColors);
        }

        /// <summary>A quad on the unit sphere, facing the eye.</summary>
        void Quad(int index, Mote mote, Color light, float cover)
        {
            var direction = GlassMesh.Direction(mote.Yaw, mote.Pitch);
            float yaw = mote.Yaw * Mathf.Deg2Rad, half = mote.Size * 0.5f * Mathf.Deg2Rad;
            var right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            var up = Vector3.Cross(direction, right) * half;
            right *= half;

            var color = Light(light, mote.Alpha, mote.Alpha * cover);
            int v = index * 4;
            motePositions[v] = direction - right - up;
            motePositions[v + 1] = direction - right + up;
            motePositions[v + 2] = direction + right + up;
            motePositions[v + 3] = direction + right - up;
            moteColors[v] = moteColors[v + 1] = moteColors[v + 2] = moteColors[v + 3] = color;
        }

        // ---- Smudge ----------------------------------------------------------------------

        /// <summary>Tiling value noise, drawn out into diagonal streaks like a wiped glass. Mostly dark.</summary>
        static Texture2D NewSmudge()
        {
            var pixels = new byte[SmudgeSize * SmudgeSize];
            for (int y = 0; y < SmudgeSize; y++)
            {
                for (int x = 0; x < SmudgeSize; x++)
                {
                    float u = x / (float)SmudgeSize, v = y / (float)SmudgeSize;
                    // Shearing by a whole tile keeps the edges matching.
                    float across = u + v;
                    float streaks = 0.5f * Noise(u, across, 4, 24) + 0.3f * Noise(u, across, 8, 56)
                        + 0.2f * Noise(u, across, 16, 96);
                    float patches = Noise(u, v, 3, 3);
                    float value = Mathf.Clamp01((streaks - 0.35f) * 2.5f) * (0.3f + 0.7f * patches);
                    pixels[y * SmudgeSize + x] = (byte)(value * 255f);
                }
            }

            var texture = new Texture2D(SmudgeSize, SmudgeSize, TextureFormat.R8, true, true)
            {
                name = "Visor smudge",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Smoothed noise on a lattice of the given size that repeats over 0..1 both ways.</summary>
        static float Noise(float u, float v, int columns, int rows)
        {
            float x = u * columns, y = v * rows;
            int left = Mathf.FloorToInt(x), bottom = Mathf.FloorToInt(y);
            float s = Mathf.SmoothStep(0f, 1f, x - left), t = Mathf.SmoothStep(0f, 1f, y - bottom);
            int x0 = left % columns, x1 = (left + 1) % columns, y0 = bottom % rows, y1 = (bottom + 1) % rows;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, rows), Hash(x1, y0, rows), s),
                Mathf.Lerp(Hash(x0, y1, rows), Hash(x1, y1, rows), s), t);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
