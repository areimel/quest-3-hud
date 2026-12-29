using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class DetectionTests
    {
        private const float Tolerance = 0.0001f;

        private static Detection Box(float x, float y, float width, float height, float confidence = 0.5f, int classId = 0)
        {
            return new Detection
            {
                ClassId = classId,
                Confidence = confidence,
                X = x,
                Y = y,
                Width = width,
                Height = height,
            };
        }

        /// <summary>Flattens rows of cx, cy, w, h, scores into either head layout.</summary>
        private static float[] Head(bool channelsFirst, params float[][] boxes)
        {
            var values = boxes[0].Length;
            var data = new float[boxes.Length * values];
            for (var b = 0; b < boxes.Length; b++)
            {
                for (var v = 0; v < values; v++)
                {
                    data[channelsFirst ? v * boxes.Length + b : b * values + v] = boxes[b][v];
                }
            }

            return data;
        }

        [Test]
        public void Area_IsWidthTimesHeight()
        {
            Assert.That(Box(0.5f, 0.5f, 0.4f, 0.5f).Area, Is.EqualTo(0.2f).Within(Tolerance));
            Assert.That(Box(0.5f, 0.5f, -0.4f, 0.5f).Area, Is.Zero);
        }

        [TestCase(0.5f, 0.5f, true)]
        [TestCase(0.25f, 0.375f, true)]
        [TestCase(0.75f, 0.625f, true)]
        [TestCase(0.76f, 0.5f, false)]
        [TestCase(0.5f, 0.37f, false)]
        public void Contains_UsesCentreAndSize(float x, float y, bool expected)
        {
            Assert.That(Box(0.5f, 0.5f, 0.5f, 0.25f).Contains(x, y), Is.EqualTo(expected));
        }

        [Test]
        public void Iou_IdenticalBoxesIsOne()
        {
            var box = Box(0.5f, 0.5f, 0.2f, 0.3f);

            Assert.That(Detection.Iou(box, box), Is.EqualTo(1f).Within(Tolerance));
        }

        [Test]
        public void Iou_PartialOverlapIsSymmetric()
        {
            var a = Box(0.25f, 0.25f, 0.5f, 0.5f);
            var b = Box(0.5f, 0.25f, 0.5f, 0.5f);

            Assert.That(Detection.Iou(a, b), Is.EqualTo(1f / 3f).Within(Tolerance));
            Assert.That(Detection.Iou(b, a), Is.EqualTo(1f / 3f).Within(Tolerance));
        }

        [Test]
        public void Iou_ContainedBoxIsAreaRatio()
        {
            var outer = Box(0.5f, 0.5f, 0.4f, 0.4f);
            var inner = Box(0.5f, 0.5f, 0.2f, 0.2f);

            Assert.That(Detection.Iou(outer, inner), Is.EqualTo(0.25f).Within(Tolerance));
        }

        [Test]
        public void Iou_SeparateOrTouchingBoxesIsZero()
        {
            var a = Box(0.25f, 0.25f, 0.5f, 0.5f);

            Assert.That(Detection.Iou(a, Box(0.9f, 0.9f, 0.1f, 0.1f)), Is.Zero);
            Assert.That(Detection.Iou(a, Box(0.75f, 0.25f, 0.5f, 0.5f)), Is.Zero);
        }

        [Test]
        public void Iou_ZeroAreaIsZeroNotNaN()
        {
            var empty = Box(0.5f, 0.5f, 0f, 0f);

            Assert.That(Detection.Iou(empty, empty), Is.Zero);
            Assert.That(Detection.Iou(empty, Box(0.5f, 0.5f, 0.2f, 0.2f)), Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Decode_ReadsBothLayouts(bool channelsFirst)
        {
            var data = Head(
                channelsFirst,
                new[] { 320f, 120f, 64f, 48f, 0.1f, 0.9f },
                new[] { 160f, 240f, 320f, 96f, 0.7f, 0.2f },
                new[] { 10f, 10f, 10f, 10f, 0.1f, 0.2f });
            var found = new List<Detection>();

            DetectionDecoder.Decode(data, 3, 2, channelsFirst, 640f, 480f, 0.5f, found);

            Assert.That(found.Count, Is.EqualTo(2));
            Assert.That(found[0].ClassId, Is.EqualTo(1));
            Assert.That(found[0].Confidence, Is.EqualTo(0.9f).Within(Tolerance));
            Assert.That(found[0].X, Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(found[0].Y, Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(found[0].Width, Is.EqualTo(0.1f).Within(Tolerance));
            Assert.That(found[0].Height, Is.EqualTo(0.1f).Within(Tolerance));
            Assert.That(found[1].ClassId, Is.EqualTo(0));
            Assert.That(found[1].X, Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(found[1].Y, Is.EqualTo(0.5f).Within(Tolerance));
        }

        [Test]
        public void Decode_KeepsScoreAtThreshold()
        {
            var found = new List<Detection>();

            DetectionDecoder.Decode(new[] { 1f, 1f, 1f, 1f, 0.5f }, 1, 1, false, 2f, 2f, 0.5f, found);

            Assert.That(found.Count, Is.EqualTo(1));
        }

        [Test]
        public void Decode_ClearsTheListFirst()
        {
            var found = new List<Detection> { Box(0.5f, 0.5f, 0.1f, 0.1f) };

            DetectionDecoder.Decode(new float[0], 0, 80, true, 640f, 640f, 0.5f, found);

            Assert.That(found, Is.Empty);
        }

        [TestCase(9, 2, 1, 640f)]
        [TestCase(11, 2, 1, 640f)]
        [TestCase(10, -2, 1, 640f)]
        [TestCase(8, 2, 0, 640f)]
        [TestCase(10, 2, 1, 0f)]
        public void Decode_BadArgumentsThrow(int length, int boxes, int classes, float inputSize)
        {
            Assert.Throws<ArgumentException>(() => DetectionDecoder.Decode(
                new float[length], boxes, classes, true, inputSize, inputSize, 0.5f, new List<Detection>()));
        }

        [Test]
        public void NonMaxSuppress_DropsOverlapsOfTheSameClassOnly()
        {
            var found = new List<Detection>
            {
                Box(0.5f, 0.5f, 0.2f, 0.2f, 0.6f),
                Box(0.51f, 0.5f, 0.2f, 0.2f, 0.9f),
                Box(0.5f, 0.5f, 0.2f, 0.2f, 0.7f, 1),
                Box(0.1f, 0.1f, 0.1f, 0.1f, 0.8f),
            };

            DetectionDecoder.NonMaxSuppress(found, 0.5f, 10);

            Assert.That(found.Select(d => d.Confidence), Is.EqualTo(new[] { 0.9f, 0.8f, 0.7f }));
        }

        [Test]
        public void NonMaxSuppress_KeepsOverlapAtThreshold()
        {
            // IoU of these two is exactly one quarter.
            var found = new List<Detection>
            {
                Box(0.5f, 0.5f, 0.5f, 0.5f, 0.9f),
                Box(0.5f, 0.5f, 0.25f, 0.25f, 0.8f),
            };

            DetectionDecoder.NonMaxSuppress(found, 0.25f, 10);

            Assert.That(found.Count, Is.EqualTo(2));
        }

        [TestCase(2, 2)]
        [TestCase(1, 1)]
        [TestCase(0, 0)]
        [TestCase(-1, 0)]
        public void NonMaxSuppress_LimitsToTheMostConfident(int maxResults, int expected)
        {
            var found = new List<Detection>
            {
                Box(0.1f, 0.1f, 0.1f, 0.1f, 0.6f),
                Box(0.5f, 0.5f, 0.1f, 0.1f, 0.9f),
                Box(0.9f, 0.9f, 0.1f, 0.1f, 0.7f),
            };

            DetectionDecoder.NonMaxSuppress(found, 0.5f, maxResults);

            Assert.That(found.Select(d => d.Confidence), Is.EqualTo(new[] { 0.9f, 0.7f, 0.6f }.Take(expected)));
        }

        [Test]
        public void NonMaxSuppress_EmptyListStaysEmpty()
        {
            var found = new List<Detection>();

            DetectionDecoder.NonMaxSuppress(found, 0.5f, 5);

            Assert.That(found, Is.Empty);
        }
    }
}
