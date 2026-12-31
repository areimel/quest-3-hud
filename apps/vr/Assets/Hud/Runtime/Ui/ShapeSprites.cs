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
    /// ShapePatterns.cs holds the fills, marks, lit rings and skirts.
    /// </summary>
    public static partial class ShapeSprites
    {
        /// <summary>Texels per canvas unit. Canvas units are millimetres at one metre.</summary>
        const int Density = 4;

        /// <summary>
        /// Share of a line sprite's width that is the line itself. The rest is a faint dark edge, which
        /// keeps the line visible against a bright wall and stops it shimmering as the head moves.
        /// </summary>
        public const float LineCore = 0.5f;
        const float LineEdgeAlpha = 0.45f;
        /// <summary>
        /// The same share in a glowing line, whose sprite is wider to hold the light, and the light's
        /// opacity beside the line at full glow.
        /// </summary>
        const float GlowCore = 0.2f, GlowSkirt = 0.6f;
        const int GlowWidth = 32;                                      // texels
        const int LineLength = 32, PlainLength = 4, LineWidth = 16;    // texels
        const int RingMinSize = 64, RingMaxSize = 256;                 // texels
        /// <summary>How much of its thickness a tapered line keeps at the very tip.</summary>
        const float TipCore = 0.3f;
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
            sprite = Create("HudFeather", pixels, size, size, Vector4.one * (border * Density));
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// A whole circular band for a filled gauge: <paramref name="thickness"/> wide, its outer edge
        /// <paramref name="inset"/> inside a square <paramref name="diameter"/> across. All canvas units.
        /// </summary>
        public static Sprite Ring(float diameter, float thickness, float inset = 0f)
        {
            string key = "Ring/" + diameter.ToString("0.0") + "/" + thickness.ToString("0.0") + "/" + inset.ToString("0.0");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int size = Mathf.Clamp(Mathf.CeilToInt(diameter * Density), RingMinSize, RingMaxSize);    // texels
            float scale = size / diameter;
            float half = thickness * scale * 0.5f;
            float middle = size * 0.5f - 1f - inset * scale - half;          // a texel for anti-aliasing
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - size * 0.5f, py = y + 0.5f - size * 0.5f;
                    float d = Mathf.Abs(Mathf.Sqrt(px * px + py * py) - middle) - half;
                    pixels[y * size + x] = White(Mathf.Clamp01(0.5f - d));
                }
            }
            sprite = Create("HudRing", pixels, size, size, Vector4.zero);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>Share of the sprite's width that is the line itself, to size the quad by.</summary>
        public static float CoreShare(float glow) { return glow > 0f ? GlowCore : LineCore; }

        static int WidthFor(float glow) { return glow > 0f ? GlowWidth : LineWidth; }

        /// <summary>
        /// A line with a soft dark edge, to stretch along its length and tint. With
        /// <paramref name="glow"/> above 0 it also has a skirt of light on both sides.
        /// </summary>
        public static Sprite Line(bool vertical, LineFade fade, float glow = 0f)
        {
            string key = "Line/" + vertical + "/" + fade + "/" + glow.ToString("0.00");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            // Few texels along the line: squeezing many into a short tick would pick a tiny mip level,
            // in which the line and its dark edge blur into one grey smudge.
            int length = fade == LineFade.None ? PlainLength : LineLength;
            int across = WidthFor(glow);
            int width = vertical ? across : length, height = vertical ? length : across;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = LineTexel(vertical ? x : y, FadeAt(((vertical ? y : x) + 0.5f) / length, fade),
                        CoreShare(glow), glow);
            sprite = Create("HudLine", pixels, width, height, Vector4.zero);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// A horizontal line whose fading ends stay <paramref name="taper"/> canvas units long and
        /// narrow to a point. Draw it sliced.
        /// </summary>
        public static Sprite Taper(float taper, LineFade fade, float glow = 0f)
        {
            int ends = Mathf.Max(1, Mathf.RoundToInt(taper));
            string key = "Taper/" + ends + "/" + fade + "/" + glow.ToString("0.00");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int start = fade == LineFade.Both || fade == LineFade.Start ? ends : 0;
            int end = fade == LineFade.Both || fade == LineFade.End ? ends : 0;
            int width = start + PlainLength + end;    // one texel per canvas unit
            int height = WidthFor(glow);
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                float along = 1f;
                if (x < start) along = (x + 0.5f) / start;
                else if (x >= width - end) along = (width - x - 0.5f) / end;
                float alpha = Mathf.SmoothStep(0f, 1f, along), core = CoreShare(glow) * Mathf.Lerp(TipCore, 1f, along);
                for (int y = 0; y < height; y++) pixels[y * width + x] = LineTexel(y, alpha, core, glow);
            }
            sprite = Create("HudTaper", pixels, width, height, new Vector4(start, 0f, end, 0f), 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// Black stays black under any tint, so one quad draws both the line and its dark edge.
        /// <paramref name="core"/> is the share of the width that is the line itself. With
        /// <paramref name="glow"/> the light outside the line takes the tint, more the further it
        /// outweighs the dark edge.
        /// </summary>
        static Color32 LineTexel(int texel, float alpha, float core, float glow)
        {
            int width = WidthFor(glow);
            float across = Mathf.Abs((texel + 0.5f) / width * 2f - 1f);
            float line = Mathf.Clamp01((core - across) * width * 0.5f + 0.5f);
            // The dark edge stays as wide as on a plain line; only the light reaches the quad's edge.
            float edgeEnd = CoreShare(glow) / LineCore;
            float edge = LineEdgeAlpha * Mathf.Clamp01((edgeEnd - across) / (edgeEnd - core));
            float light = line;
            if (glow > 0f)
            {
                float falloff = Mathf.Clamp01((1f - across) / (1f - core));
                float skirt = glow * GlowSkirt * falloff * falloff;
                edge = Mathf.Max(edge, skirt);
                // The texture is sRGB, and the share of light is meant in linear terms.
                light = Mathf.LinearToGammaSpace(Mathf.Lerp(edge > 0f ? skirt / edge : 0f, 1f, line));
            }
            byte tone = (byte)Mathf.RoundToInt(Mathf.Clamp01(light) * 255f);
            return new Color32(tone, tone, tone, White(alpha * Mathf.Lerp(edge, 1f, line)).a);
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

            return Create("HudShape " + corner, pixels, size, size, Vector4.one * (border * Density));
        }

        static Color32 White(float alpha) { return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f)); }

        /// <summary><paramref name="border"/> is the nine-slice border in texels: left, bottom, right, top.</summary>
        static Sprite Create(string name, Color32[] pixels, int width, int height, Vector4 border,
            int density = Density, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);

            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f),
                100f * density, 0, SpriteMeshType.FullRect, border);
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
