using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Turns a detector's raw output into <see cref="Detection"/> boxes.</summary>
    public static class DetectionDecoder
    {
        private const int BoxValues = 4;

        /// <summary>
        /// Reads a flattened YOLO head output for one image. Each box has cx, cy, w, h in input
        /// pixels followed by one score per class. With <paramref name="channelsFirst"/> the layout
        /// is [4 + classCount, boxCount], otherwise [boxCount, 4 + classCount].
        /// <paramref name="into"/> is cleared first, then receives one detection, in box order, for
        /// each box whose best class score is at least <paramref name="minConfidence"/>.
        /// </summary>
        /// <exception cref="ArgumentException">The counts, input size or data length are wrong.</exception>
        public static void Decode(
            float[] data,
            int boxCount,
            int classCount,
            bool channelsFirst,
            float inputWidth,
            float inputHeight,
            float minConfidence,
            List<Detection> into)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (into == null)
            {
                throw new ArgumentNullException(nameof(into));
            }

            if (boxCount < 0 || classCount < 1)
            {
                throw new ArgumentException("Need boxCount >= 0 and classCount >= 1.");
            }

            if (!(inputWidth > 0f) || !(inputHeight > 0f))
            {
                throw new ArgumentException("Input size must be positive.");
            }

            var valueCount = BoxValues + (long)classCount;
            if (data.Length != boxCount * valueCount)
            {
                throw new ArgumentException(
                    $"Expected {boxCount * valueCount} values, got {data.Length}.", nameof(data));
            }

            into.Clear();

            // Distance in the array between neighbouring boxes, and between neighbouring values.
            var boxStride = channelsFirst ? 1 : (int)valueCount;
            var valueStride = channelsFirst ? boxCount : 1;

            for (var box = 0; box < boxCount; box++)
            {
                var start = box * boxStride;
                var bestClass = -1;
                var bestScore = float.NegativeInfinity;
                for (var c = 0; c < classCount; c++)
                {
                    var score = data[start + (BoxValues + c) * valueStride];
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestClass = c;
                    }
                }

                if (bestClass < 0 || !(bestScore >= minConfidence))
                {
                    continue;
                }

                into.Add(new Detection
                {
                    ClassId = bestClass,
                    Confidence = bestScore,
                    X = data[start] / inputWidth,
                    Y = data[start + valueStride] / inputHeight,
                    Width = data[start + 2 * valueStride] / inputWidth,
                    Height = data[start + 3 * valueStride] / inputHeight,
                });
            }
        }

        /// <summary>
        /// Removes duplicate boxes in place. Going from the highest confidence down, a box is dropped
        /// if its IoU with a kept box of the same class exceeds <paramref name="iouThreshold"/>.
        /// At most <paramref name="maxResults"/> remain, sorted by confidence, highest first.
        /// </summary>
        public static void NonMaxSuppress(List<Detection> detections, float iouThreshold, int maxResults)
        {
            detections.Sort((a, b) => b.Confidence.CompareTo(a.Confidence));

            // The front of the list holds the boxes kept so far.
            var kept = 0;
            for (var i = 0; i < detections.Count && kept < maxResults; i++)
            {
                var candidate = detections[i];
                if (!Duplicates(detections, kept, candidate, iouThreshold))
                {
                    detections[kept] = candidate;
                    kept++;
                }
            }

            detections.RemoveRange(kept, detections.Count - kept);
        }

        private static bool Duplicates(List<Detection> detections, int kept, Detection candidate, float iouThreshold)
        {
            for (var i = 0; i < kept; i++)
            {
                if (detections[i].ClassId == candidate.ClassId
                    && Detection.Iou(detections[i], candidate) > iouThreshold)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
