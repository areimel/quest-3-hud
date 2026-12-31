using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class DetectorModelTests
    {
        private const float Tolerance = 0.00001f;

        [Test]
        public void Yolo11n_HasTheExportedShape()
        {
            DetectorModel model = DetectorModel.Yolo11n;

            Assert.That(model.InputSize, Is.EqualTo(416));
            Assert.That(model.BoxCount, Is.EqualTo(3549));
            Assert.That(model.RawValues, Is.EqualTo(84 * 3549));
            Assert.That(model.PixelScale, Is.EqualTo(1f));
            Assert.That(model.Bgr, Is.False);
            Assert.That(model.YoloxHead, Is.False);
        }

        [Test]
        public void YoloxTiny_KeepsTodaysValues()
        {
            DetectorModel model = DetectorModel.YoloxTiny;

            Assert.That(model.RawValues, Is.EqualTo(85 * 3549));
            Assert.That(model.PixelScale, Is.EqualTo(255f));
            Assert.That(model.Bgr, Is.True);
            Assert.That(model.YoloxHead, Is.True);
        }

        [Test]
        public void Shared_IsYolo11n()
        {
            Assert.That(DetectorModel.Shared, Is.SameAs(DetectorModel.Yolo11n));
        }

        [Test]
        public void Budget_StartsAtTheFirstPreset()
        {
            DetectorBudget[] presets = DetectorBudget.Presets;

            Assert.That(presets.Length, Is.EqualTo(3));
            Assert.That(presets[0].Layers, Is.EqualTo(12));
            Assert.That(presets[0].Milliseconds, Is.EqualTo(2.0));
            Assert.That(presets[1].Layers, Is.EqualTo(24));
            Assert.That(presets[1].Milliseconds, Is.EqualTo(4.0));
            Assert.That(presets[2].Layers, Is.EqualTo(48));
            Assert.That(presets[2].Milliseconds, Is.EqualTo(6.0));
            Assert.That(DetectorBudget.Shared.Layers, Is.EqualTo(presets[0].Layers));
            Assert.That(DetectorBudget.Shared.Milliseconds, Is.EqualTo(presets[0].Milliseconds));
        }

        [Test]
        public void Decode_ReadsAnUltralyticsLayout()
        {
            // Channels first: value v of box b is at v * boxCount + b.
            const int boxes = 3;
            var data = new float[84 * boxes];
            data[0 * boxes + 1] = 208f;
            data[1 * boxes + 1] = 156f;
            data[2 * boxes + 1] = 104f;
            data[3 * boxes + 1] = 78f;
            data[4 * boxes + 1] = 0.9f;
            var into = new List<Detection>();

            DetectionDecoder.Decode(data, boxes, 80, true, 416f, 312f, 0.35f, into);

            Assert.That(into.Count, Is.EqualTo(1));
            Assert.That(into[0].ClassId, Is.EqualTo(0));
            Assert.That(into[0].X, Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(into[0].Y, Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(into[0].Width, Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(into[0].Height, Is.EqualTo(0.25f).Within(Tolerance));
            Assert.That(into[0].Confidence, Is.EqualTo(0.9f).Within(Tolerance));
        }
    }
}
