using System;

namespace Hud.Core
{
    /// <summary>
    /// One object found in a camera image. Positions and sizes are normalised 0..1 in the image,
    /// with y pointing down.
    /// </summary>
    public struct Detection
    {
        public int ClassId;

        public float Confidence;

        /// <summary>Horizontal centre of the box.</summary>
        public float X;

        /// <summary>Vertical centre of the box.</summary>
        public float Y;

        public float Width;

        public float Height;

        /// <summary>Box area; zero if either side is not positive.</summary>
        public float Area => Math.Max(0f, Width) * Math.Max(0f, Height);

        /// <summary>True if the point is inside the box or on its edge.</summary>
        public bool Contains(float x, float y)
        {
            return Math.Abs(x - X) <= Width / 2f && Math.Abs(y - Y) <= Height / 2f;
        }

        /// <summary>Intersection over union, 0..1. Zero when the union has no area.</summary>
        public static float Iou(Detection a, Detection b)
        {
            var overlapWidth = Overlap(a.X, a.Width, b.X, b.Width);
            var overlapHeight = Overlap(a.Y, a.Height, b.Y, b.Height);
            var intersection = overlapWidth * overlapHeight;
            var union = a.Area + b.Area - intersection;
            return union > 0f ? intersection / union : 0f;
        }

        /// <summary>Length shared by two spans given as centre and size.</summary>
        private static float Overlap(float centreA, float sizeA, float centreB, float sizeB)
        {
            var start = Math.Max(centreA - sizeA / 2f, centreB - sizeB / 2f);
            var end = Math.Min(centreA + sizeA / 2f, centreB + sizeB / 2f);
            return Math.Max(0f, end - start);
        }
    }
}
