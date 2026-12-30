using System;

namespace Hud.Core
{
    /// <summary>
    /// Applies the YOLOX grid decode to a raw head output, giving the rows that
    /// <see cref="DetectionDecoder"/> reads.
    /// </summary>
    public static class YoloxHead
    {
        private const int BoxValues = 4;

        // The box values and objectness that come before the class scores in a raw row.
        private const int RawValues = 5;

        private static readonly int[] Strides = { 8, 16, 32 };

        /// <summary>The number of boxes the head predicts for a square input of this size.</summary>
        public static int BoxCount(int inputSize)
        {
            var count = 0;
            foreach (var stride in Strides)
            {
                var cells = inputSize / stride;
                count += cells * cells;
            }

            return count;
        }

        /// <summary>
        /// <paramref name="raw"/> is [boxCount, 5 + classCount]: dx, dy, log w, log h, objectness,
        /// then class scores. <paramref name="into"/> is [boxCount, 4 + classCount] and receives
        /// cx, cy, w, h in input pixels, then each class score multiplied by objectness. Rows run
        /// through strides 8, 16 and 32, each grid row by row.
        /// </summary>
        /// <exception cref="ArgumentException">The counts, input size or array lengths are wrong.</exception>
        public static void Expand(float[] raw, int inputSize, int classCount, float[] into)
        {
            if (raw == null)
            {
                throw new ArgumentNullException(nameof(raw));
            }

            if (into == null)
            {
                throw new ArgumentNullException(nameof(into));
            }

            if (inputSize < 1 || classCount < 1)
            {
                throw new ArgumentException("Need inputSize >= 1 and classCount >= 1.");
            }

            var boxCount = BoxCount(inputSize);
            var rawCount = RawValues + (long)classCount;
            var intoCount = BoxValues + (long)classCount;
            if (raw.Length != boxCount * rawCount)
            {
                throw new ArgumentException(
                    $"Expected {boxCount * rawCount} values, got {raw.Length}.", nameof(raw));
            }

            if (into.Length != boxCount * intoCount)
            {
                throw new ArgumentException(
                    $"Expected room for {boxCount * intoCount} values, got {into.Length}.", nameof(into));
            }

            var from = 0;
            var to = 0;
            foreach (var stride in Strides)
            {
                var cells = inputSize / stride;
                for (var gridY = 0; gridY < cells; gridY++)
                {
                    for (var gridX = 0; gridX < cells; gridX++)
                    {
                        into[to] = (raw[from] + gridX) * stride;
                        into[to + 1] = (raw[from + 1] + gridY) * stride;
                        into[to + 2] = (float)Math.Exp(raw[from + 2]) * stride;
                        into[to + 3] = (float)Math.Exp(raw[from + 3]) * stride;

                        var objectness = raw[from + BoxValues];
                        for (var c = 0; c < classCount; c++)
                        {
                            into[to + BoxValues + c] = raw[from + RawValues + c] * objectness;
                        }

                        from += (int)rawCount;
                        to += (int)intoCount;
                    }
                }
            }
        }
    }
}
