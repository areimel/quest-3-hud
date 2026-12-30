using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Two camera textures used in turn, so the image behind the latest detection is kept while the next
    /// one is written. Each has the head pose it was taken from.
    /// </summary>
    internal sealed class FramePair : System.IDisposable
    {
        const float CropPadding = 0.15f;
        const int CropMaxSide = 512;

        readonly Texture2D[] textures = new Texture2D[2];
        readonly Pose[] heads = new Pose[2];
        readonly bool[] filled = new bool[2];
        int current = -1;

        int NextIndex { get { return current == 0 ? 1 : 0; } }

        /// <summary>The newest frame; null before the first swap.</summary>
        public Texture2D Current { get { return current < 0 ? null : textures[current]; } }

        /// <summary>The texture to write the next frame into, made again if the size has changed.</summary>
        public Texture2D Next(int width, int height)
        {
            int index = NextIndex;
            Texture2D texture = textures[index];
            if (texture != null && texture.width == width && texture.height == height) return texture;

            if (texture != null) Object.Destroy(texture);
            filled[index] = false;
            textures[index] = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            return textures[index];
        }

        /// <summary>Makes the written texture the current one.</summary>
        public void Swap(Pose head)
        {
            current = NextIndex;
            heads[current] = head;
            filled[current] = true;
        }

        /// <summary>
        /// The frame behind the latest detection: the current one if the detector is idle, else the other.
        /// -1 if that one was never filled.
        /// </summary>
        public int Result(bool idle)
        {
            if (current < 0) return -1;
            int index = idle ? current : 1 - current;
            return filled[index] ? index : -1;
        }

        /// <summary>The head pose of a frame returned by <see cref="Result"/>.</summary>
        public Pose Head(int index) { return heads[index]; }

        /// <summary>
        /// A copy of the box, padded and no larger than 512 pixels a side. Null without a frame or if
        /// nothing of the box is in the image. The caller destroys it.
        /// </summary>
        public Texture2D Crop(int index, Detection box)
        {
            if (index < 0 || textures[index] == null) return null;
            Texture2D source = textures[index];

            float halfWidth = box.Width * (0.5f + CropPadding), halfHeight = box.Height * (0.5f + CropPadding);
            float left = Mathf.Clamp01(box.X - halfWidth), right = Mathf.Clamp01(box.X + halfWidth);
            float top = Mathf.Clamp01(box.Y - halfHeight), bottom = Mathf.Clamp01(box.Y + halfHeight);
            float width = (right - left) * source.width, height = (bottom - top) * source.height;
            if (!(width > 0f && height > 0f)) return null;

            float shrink = Mathf.Min(1f, CropMaxSide / Mathf.Max(width, height));
            var crop = new Texture2D(Mathf.Max(1, Mathf.RoundToInt(width * shrink)),
                Mathf.Max(1, Mathf.RoundToInt(height * shrink)), TextureFormat.RGB24, false);
            // Boxes are y down and texture coordinates y up.
            Copy(source, crop, new Vector2(right - left, bottom - top), new Vector2(left, 1f - bottom));
            return crop;
        }

        /// <summary>Draws part of a texture, scaled to fill another, and leaves it readable there.</summary>
        public static void Copy(Texture source, Texture2D into, Vector2 scale, Vector2 offset)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = RenderTexture.GetTemporary(into.width, into.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, temporary, scale, offset);
            RenderTexture.active = temporary;
            into.ReadPixels(new Rect(0f, 0f, into.width, into.height), 0, 0);
            into.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temporary);
        }

        public void Dispose()
        {
            for (int i = 0; i < textures.Length; i++)
            {
                if (textures[i] != null) Object.Destroy(textures[i]);
                textures[i] = null;
                filled[i] = false;
            }
            current = -1;
        }
    }
}
