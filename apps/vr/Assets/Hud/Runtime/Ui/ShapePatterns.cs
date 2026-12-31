using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>Tiled fills, registration marks, lit rings and the light around a panel.</summary>
    public static partial class ShapeSprites
    {
        const int HalftoneSize = 32, CheckerSize = 16, CrossSize = 32;   // texels
        const float HalftoneRadius = 5.5f;
        /// <summary>A checker square is half the tile; this many texels per unit makes it 4 units.</summary>
        const int CheckerDensity = 2;
        /// <summary>Half widths of a cross's arms and of its dark edge, in texels.</summary>
        const float CrossArm = 1.8f, CrossEdge = 3.2f;
        const int SkirtDensity = 2;
        /// <summary>How far a skirt's light spills inside the shape, in canvas units.</summary>
        const float SkirtInside = 2f;
        /// <summary>Width of a lit ring's dark edge, in canvas units.</summary>
        const float RingEdge = 1f;

        /// <summary>Dots on a diagonal lattice, to tile.</summary>
        public static Sprite Halftone()
        {
            Sprite sprite;
            if (Cache.TryGetValue("Halftone", out sprite) && sprite != null) return sprite;

            var pixels = new Color32[HalftoneSize * HalftoneSize];
            const float Near = HalftoneSize * 0.25f, Far = HalftoneSize * 0.75f;
            for (int y = 0; y < HalftoneSize; y++)
            {
                for (int x = 0; x < HalftoneSize; x++)
                {
                    var at = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(Vector2.Distance(at, new Vector2(Near, Near)), Vector2.Distance(at, new Vector2(Far, Far)));
                    pixels[y * HalftoneSize + x] = White(Mathf.Clamp01(HalftoneRadius + 0.5f - d));
                }
            }
            sprite = Create("HudHalftone", pixels, HalftoneSize, HalftoneSize, Vector4.zero, wrap: TextureWrapMode.Repeat);
            Cache["Halftone"] = sprite;
            return sprite;
        }

        /// <summary>A two by two checker, to tile.</summary>
        public static Sprite Checker()
        {
            Sprite sprite;
            if (Cache.TryGetValue("Checker", out sprite) && sprite != null) return sprite;

            var pixels = new Color32[CheckerSize * CheckerSize];
            int half = CheckerSize / 2;
            for (int y = 0; y < CheckerSize; y++)
                for (int x = 0; x < CheckerSize; x++)
                    pixels[y * CheckerSize + x] = White((x < half) == (y < half) ? 1f : 0f);
            sprite = Create("HudChecker", pixels, CheckerSize, CheckerSize, Vector4.zero, CheckerDensity, TextureWrapMode.Repeat);
            Cache["Checker"] = sprite;
            return sprite;
        }

        /// <summary>A thin plus sign with a soft dark edge, which stays dark under any tint.</summary>
        public static Sprite Cross()
        {
            Sprite sprite;
            if (Cache.TryGetValue("Cross", out sprite) && sprite != null) return sprite;

            var pixels = new Color32[CrossSize * CrossSize];
            float half = CrossSize * 0.5f;
            for (int y = 0; y < CrossSize; y++)
            {
                for (int x = 0; x < CrossSize; x++)
                {
                    float ax = Mathf.Abs(x + 0.5f - half), ay = Mathf.Abs(y + 0.5f - half);
                    // Distance outside the two arms, which stop short of the texture's border.
                    float reach = half - CrossEdge;
                    float upright = Mathf.Max(ax - CrossArm, ay - reach);
                    float flat = Mathf.Max(ay - CrossArm, ax - reach);
                    float d = Mathf.Min(upright, flat);
                    float line = Mathf.Clamp01(0.5f - d);
                    float edge = LineEdgeAlpha * Mathf.Clamp01(1f - d / CrossEdge);
                    byte tone = (byte)Mathf.RoundToInt(line * 255f);
                    pixels[y * CrossSize + x] = new Color32(tone, tone, tone, White(Mathf.Lerp(edge, 1f, line)).a);
                }
            }
            sprite = Create("HudCross", pixels, CrossSize, CrossSize, Vector4.zero);
            Cache["Cross"] = sprite;
            return sprite;
        }

        /// <summary>
        /// Light around the outside of a panel, to draw sliced and tinted on a rectangle
        /// <paramref name="reach"/> units larger than the panel on every side. All canvas units.
        /// </summary>
        public static Sprite Skirt(CornerStyle corner, float radius, float reach)
        {
            if (corner == CornerStyle.Square) radius = 0f;
            reach = Mathf.Max(1f, reach);
            string key = "Skirt/" + corner + "/" + radius.ToString("0.0") + "/" + reach.ToString("0.0");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int border = Mathf.CeilToInt(reach + Mathf.Max(radius, SkirtInside)) + 1;   // canvas units
            int size = (border * 2 + 2) * SkirtDensity;                                 // texels
            float half = size * 0.5f - reach * SkirtDensity;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Distance(corner, x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, half,
                        radius * SkirtDensity) / SkirtDensity;
                    float near = Mathf.Clamp01(d >= 0f ? 1f - d / reach : 1f + d / SkirtInside);
                    pixels[y * size + x] = White(near * near);
                }
            }
            sprite = Create("HudSkirt", pixels, size, size, Vector4.one * (border * SkirtDensity), SkirtDensity);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// As <see cref="Ring"/>, with a dark edge either side and, with <paramref name="glow"/> above
        /// 0, a skirt of light. <paramref name="inset"/> must leave room for them.
        /// </summary>
        public static Sprite LitRing(float diameter, float thickness, float inset, float glow)
        {
            string key = "LitRing/" + diameter.ToString("0.0") + "/" + thickness.ToString("0.0") + "/"
                + inset.ToString("0.0") + "/" + glow.ToString("0.00");
            Sprite sprite;
            if (Cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

            int size = Mathf.Clamp(Mathf.CeilToInt(diameter * Density), RingMinSize, RingMaxSize);    // texels
            float scale = size / diameter;
            float middle = diameter * 0.5f - inset - thickness * 0.5f;                                // canvas units
            float reach = Mathf.Max(RingEdge, inset);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - size * 0.5f, py = y + 0.5f - size * 0.5f;
                    float d = Mathf.Abs(Mathf.Sqrt(px * px + py * py) / scale - middle) - thickness * 0.5f;
                    float line = Mathf.Clamp01(0.5f - d * scale);
                    float edge = LineEdgeAlpha * Mathf.Clamp01(1f - d / RingEdge);
                    float falloff = Mathf.Clamp01(1f - d / reach);
                    float skirt = glow * GlowSkirt * falloff * falloff;
                    float behind = Mathf.Max(edge, skirt);
                    // As in LineTexel: the texture is sRGB, and the share of light is meant in linear terms.
                    float light = glow > 0f
                        ? Mathf.LinearToGammaSpace(Mathf.Lerp(behind > 0f ? skirt / behind : 0f, 1f, line))
                        : line;
                    byte tone = (byte)Mathf.RoundToInt(Mathf.Clamp01(light) * 255f);
                    pixels[y * size + x] = new Color32(tone, tone, tone, White(Mathf.Lerp(behind, 1f, line)).a);
                }
            }
            sprite = Create("HudLitRing", pixels, size, size, Vector4.zero);
            Cache[key] = sprite;
            return sprite;
        }
    }
}
