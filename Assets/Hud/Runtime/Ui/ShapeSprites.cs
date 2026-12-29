using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>Which ends of a line fade to nothing. Start is the left or the bottom.</summary>
    public enum LineFade { None, Both, Start, End }

    /// <summary>
    /// Draws the shapes themes ask for (rounded, notched and square panels, soft patches, tapered
    /// lines) at runtime, so the project needs no image assets and a theme can pick any radius or stroke.
    /// </summary>
    public static class ShapeSprites
    {
        /// <summary>Texels per canvas unit. Canvas units are millimetres at one metre.</summary>
        const int Density = 4;

        /// <summary>
        /// Share of a line sprite's width that is the line itself. The rest is a faint dark edge, which
        /// keeps the line visible against a bright wall and stops it shimmering as the head moves.
        /// </summary>
        public const float LineCore = 0.4f;
        const float LineEdgeAlpha = 0.6f;
        const int LineLength = 128, LineWidth = 16;    // texels
        /// <summary>Share of a line's length that fades, at each end or at the only fading end.</summary>
        const float BothEndsFade = 0.35f, OneEndFade = 0.6f;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Fill(CornerStyle corner, float radius) { return Get(corner, radius, 0f); }

        public static Sprite Outline(CornerStyle corner, float radius, float stroke)
        {
            return Get(corner, radius, Mathf.Max(0.5f, stroke));
        }

        /// <summary>A rectangle whose edge fades out over <paramref name="feather"/> canvas units.</summary>
        public static Sprite Feather(float feather)
        {
            string key = "Feather/" + feather.ToString("0.0");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int border = Mathf.CeilToInt(feather);
            int size = (border * 2 + 2) * Density;
            float half = size * 0.5f, reach = feather * Density;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Distance(CornerStyle.Rounded, x + 0.5f - half, y + 0.5f - half, half, reach);
                    pixels[y * size + x] = White(Mathf.SmoothStep(0f, 1f, -d / reach));
                }
            }
            sprite = Create("HudFeather", pixels, size, size, border * Density);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>A line with a soft dark edge, to stretch along its length and tint.</summary>
        public static Sprite Line(bool vertical, LineFade fade)
        {
            string key = "Line/" + vertical + "/" + fade;
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int width = vertical ? LineWidth : LineLength, height = vertical ? LineLength : LineWidth;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float along = ((vertical ? y : x) + 0.5f) / LineLength;
                    float across = Mathf.Abs(((vertical ? x : y) + 0.5f) / LineWidth * 2f - 1f);
                    bool core = across < LineCore;
                    float alpha = core ? 1f : LineEdgeAlpha * (1f - across) / (1f - LineCore);
                    // Black stays black under any tint, so one quad draws both the line and its edge.
                    byte tone = core ? (byte)255 : (byte)0;
                    pixels[y * width + x] = new Color32(tone, tone, tone, White(alpha * FadeAt(along, fade)).a);
                }
            }
            sprite = Create("HudLine", pixels, width, height, 0);
            Cache[key] = sprite;
            return sprite;
        }

        static float FadeAt(float along, LineFade fade)
        {
            switch (fade)
            {
                case LineFade.Both: return Mathf.SmoothStep(0f, 1f, Mathf.Min(along, 1f - along) / BothEndsFade);
                case LineFade.Start: return Mathf.SmoothStep(0f, 1f, along / OneEndFade);
                case LineFade.End: return Mathf.SmoothStep(0f, 1f, (1f - along) / OneEndFade);
                default: return 1f;
            }
        }

        static Sprite Get(CornerStyle corner, float radius, float stroke)
        {
            if (corner == CornerStyle.Square) radius = 0f;
            string key = corner + "/" + radius.ToString("0.0") + "/" + stroke.ToString("0.0");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;
            sprite = Draw(corner, radius, stroke);
            Cache[key] = sprite;
            return sprite;
        }

        static Sprite Draw(CornerStyle corner, float radius, float stroke)
        {
            int border = Mathf.CeilToInt(Mathf.Max(radius, stroke)) + 2;      // canvas units
            int size = (border * 2 + 2) * Density;                            // texels
            float half = size * 0.5f - 1f;                                    // leave a texel for anti-aliasing
            float r = radius * Density, s = stroke * Density;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - size * 0.5f, py = y + 0.5f - size * 0.5f;
                    float d = Distance(corner, px, py, half, r);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (stroke > 0f) alpha *= Mathf.Clamp01(0.5f + d + s);
                    pixels[y * size + x] = White(alpha);
                }
            }

            return Create("HudShape " + corner, pixels, size, size, border * Density);
        }

        static Color32 White(float alpha) { return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f)); }

        /// <summary><paramref name="border"/> is the nine-slice border in texels.</summary>
        static Sprite Create(string name, Color32[] pixels, int width, int height, int border)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);

            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                100f * Density, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>Signed distance in texels to the shape edge; negative inside.</summary>
        static float Distance(CornerStyle corner, float x, float y, float half, float r)
        {
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
            switch (corner)
            {
                case CornerStyle.Rounded:
                {
                    float qx = ax - (half - r), qy = ay - (half - r);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                }
                case CornerStyle.Notched:
                {
                    // Chamfer the top-left and bottom-right corners.
                    float box = Mathf.Max(ax - half, ay - half);
                    float limit = 2f * half - r;
                    float topLeft = (-x + y - limit) * 0.70710678f;
                    float bottomRight = (x - y - limit) * 0.70710678f;
                    return Mathf.Max(box, Mathf.Max(topLeft, bottomRight));
                }
                default:
                    return Mathf.Max(ax - half, ay - half);
            }
        }
    }
}
