using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Draws the panel shapes themes ask for (rounded, notched, square) as nine-sliced sprites at
    /// runtime, so the project needs no image assets and a theme can pick any radius or stroke.
    /// </summary>
    public static class ShapeSprites
    {
        /// <summary>Texels per canvas unit. Canvas units are millimetres at one metre.</summary>
        const int Density = 4;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Fill(CornerStyle corner, float radius) { return Get(corner, radius, 0f); }

        public static Sprite Outline(CornerStyle corner, float radius, float stroke)
        {
            return Get(corner, radius, Mathf.Max(0.5f, stroke));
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
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "HudShape " + corner,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);

            float b = border * Density;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                100f * Density, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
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
