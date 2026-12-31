using System;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class YoloxHeadTests
    {
        // A 32 pixel input has 16 + 4 + 1 = 21 boxes.
        private const int Size = 32;
        private const int Boxes = 21;
        private const int Classes = 2;
        private const int RawRow = 5 + Classes;
        private const int Row = 4 + Classes;
        private const float Tolerance = 1e-4f;

        [Test]
        public void BoxCountSumsTheThreeGrids()
        {
            Assert.That(YoloxHead.BoxCount(416), Is.EqualTo(3549));
            Assert.That(YoloxHead.BoxCount(Size), Is.EqualTo(Boxes));
        }

        [TestCase(5, 8, 1, 1)]
        [TestCase(16, 16, 0, 0)]
        [TestCase(19, 16, 1, 1)]
        [TestCase(20, 32, 0, 0)]
        public void ExpandPlacesEachRowOnItsGrid(int row, int stride, int gridX, int gridY)
        {
            var raw = new float[Boxes * RawRow];
            var start = row * RawRow;
            raw[start] = 0.5f;
            raw[start + 1] = 0.25f;
            raw[start + 2] = (float)Math.Log(2.0);
            raw[start + 3] = (float)Math.Log(3.0);

            var into = Expand(raw);

            Assert.That(into[row * Row], Is.EqualTo((0.5f + gridX) * stride).Within(Tolerance));
            Assert.That(into[row * Row + 1], Is.EqualTo((0.25f + gridY) * stride).Within(Tolerance));
            Assert.That(into[row * Row + 2], Is.EqualTo(2f * stride).Within(Tolerance));
            Assert.That(into[row * Row + 3], Is.EqualTo(3f * stride).Within(Tolerance));
        }

        [Test]
        public void ExpandRunsAlongXBeforeY()
        {
            var into = Expand(new float[Boxes * RawRow]);

            // Row 1 is one cell to the right, row 4 one cell down.
            Assert.That(into[Row], Is.EqualTo(8f));
            Assert.That(into[Row + 1], Is.EqualTo(0f));
            Assert.That(into[4 * Row], Is.EqualTo(0f));
            Assert.That(into[4 * Row + 1], Is.EqualTo(8f));
        }

        [Test]
        public void ExpandMultipliesScoresByObjectness()
        {
            var raw = new float[Boxes * RawRow];
            var start = 5 * RawRow;
            raw[start + 4] = 0.5f;
            raw[start + 5] = 0.8f;
            raw[start + 6] = 0.2f;

            var into = Expand(raw);

            Assert.That(into[5 * Row + 4], Is.EqualTo(0.4f).Within(Tolerance));
            Assert.That(into[5 * Row + 5], Is.EqualTo(0.1f).Within(Tolerance));
        }

        [Test]
        public void ExpandRejectsBadLengths()
        {
            var raw = new float[Boxes * RawRow];
            var into = new float[Boxes * Row];

            Assert.Throws<ArgumentException>(
                () => YoloxHead.Expand(new float[raw.Length - 1], Size, Classes, into));
            // A recycled GPU buffer is longer than the output; it must be refused, not half read.
            Assert.Throws<ArgumentException>(
                () => YoloxHead.Expand(new float[raw.Length + 1], Size, Classes, into));
            Assert.Throws<ArgumentException>(
                () => YoloxHead.Expand(raw, Size, Classes, new float[into.Length + 1]));
            Assert.Throws<ArgumentException>(() => YoloxHead.Expand(raw, 64, Classes, into));
        }

        [Test]
        public void ExpandedRowsDecodeWithTheCameraImageSize()
        {
            // Row 5 is centred on (12, 12) and is 16 by 8 pixels.
            var raw = new float[Boxes * RawRow];
            var start = 5 * RawRow;
            raw[start] = 0.5f;
            raw[start + 1] = 0.5f;
            raw[start + 2] = (float)Math.Log(2.0);
            raw[start + 4] = 0.9f;
            raw[start + 6] = 1f;

            var list = new List<Detection>();
            DetectionDecoder.Decode(Expand(raw), Boxes, Classes, false, 32f, 24f, 0.3f, list);

            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list[0].ClassId, Is.EqualTo(1));
            Assert.That(list[0].Confidence, Is.EqualTo(0.9f).Within(Tolerance));
            Assert.That(list[0].X, Is.EqualTo(12f / 32f).Within(Tolerance));
            Assert.That(list[0].Y, Is.EqualTo(12f / 24f).Within(Tolerance));
            Assert.That(list[0].Width, Is.EqualTo(16f / 32f).Within(Tolerance));
            Assert.That(list[0].Height, Is.EqualTo(8f / 24f).Within(Tolerance));
        }

        private static float[] Expand(float[] raw)
        {
            var into = new float[Boxes * Row];
            YoloxHead.Expand(raw, Size, Classes, into);
            return into;
        }
    }
}
