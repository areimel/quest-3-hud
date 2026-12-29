using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class ToolPlaneTests
    {
        private const float UnitTolerance = 0.5f;
        private const float ImageTolerance = 0.002f;

        /// <summary>A square 90 degree camera facing the same way as the canvas.</summary>
        private static readonly CameraView Aligned = new CameraView(90f, 90f, 0f, -9f);

        private static Detection Box(float x, float y, float width, float height)
        {
            return new Detection { X = x, Y = y, Width = width, Height = height };
        }

        private static FlatRect Place(Detection box, CameraView view)
        {
            FlatRect rect;
            Assert.IsTrue(ToolPlane.TryPlace(box, view, out rect));
            return rect;
        }

        private static void AssertAimedBoxIsCentred(CameraView view)
        {
            float x, y;
            ToolPlane.Aim(view, out x, out y);
            FlatRect rect = Place(Box(x, y, 0.02f, 0.02f), view);
            Assert.AreEqual(0f, rect.X, 2f);
            Assert.AreEqual(0f, rect.Y, 2f);
        }

        [Test]
        public void ThePlaneFacesTheCentreSection()
        {
            Assert.AreEqual(-9f, ToolPlane.PitchDegrees, 0.001f);
        }

        [Test]
        public void ALevelCameraAimsBelowTheMiddleOfItsImage()
        {
            var view = new CameraView(70f, 55f);
            float x, y;
            ToolPlane.Aim(view, out x, out y);
            Assert.AreEqual(0.5f, x, ImageTolerance);
            Assert.AreEqual(0.652f, y, ImageTolerance);
            AssertAimedBoxIsCentred(view);
        }

        [Test]
        public void AnAlignedCameraAimsAtTheMiddleOfItsImage()
        {
            float x, y;
            ToolPlane.Aim(Aligned, out x, out y);
            Assert.AreEqual(0.5f, x, ImageTolerance);
            Assert.AreEqual(0.5f, y, ImageTolerance);
        }

        [Test]
        public void ABoxKeepsItsShapeOnAnAlignedCamera()
        {
            FlatRect rect = Place(Box(0.5f, 0.5f, 0.2f, 0.1f), Aligned);
            Assert.AreEqual(0f, rect.X, UnitTolerance);
            Assert.AreEqual(0f, rect.Y, UnitTolerance);
            Assert.AreEqual(400f, rect.Width, UnitTolerance);
            Assert.AreEqual(200f, rect.Height, UnitTolerance);
        }

        [Test]
        public void ABoxToTheRightIsPlacedToTheRight()
        {
            FlatRect rect = Place(Box(0.6f, 0.5f, 0.2f, 0.1f), Aligned);
            Assert.AreEqual(200f, rect.X, UnitTolerance);
        }

        [Test]
        public void ABoxAboveTheMiddleIsPlacedUpwards()
        {
            FlatRect rect = Place(Box(0.5f, 0.4f, 0.2f, 0.1f), Aligned);
            Assert.AreEqual(200f, rect.Y, UnitTolerance);
        }

        [Test]
        public void ATiltedAndTurnedCameraStillCentresTheAimedBox()
        {
            AssertAimedBoxIsCentred(new CameraView(70f, 55f, 5f, -4f));
        }

        [Test]
        public void ABoxCentredOffTheCanvasIsRefused()
        {
            FlatRect rect;
            Assert.IsFalse(ToolPlane.TryPlace(Box(0.95f, 0.5f, 0.2f, 0.1f), Aligned, out rect));
        }

        [Test]
        public void ABoxLargerThanTheCanvasIsClipped()
        {
            FlatRect rect = Place(Box(0.5f, 0.5f, 1f, 1f), Aligned);
            Assert.AreEqual(0f, rect.X, UnitTolerance);
            Assert.AreEqual(0f, rect.Y, UnitTolerance);
            Assert.AreEqual(ToolPlane.Width, rect.Width, UnitTolerance);
            Assert.AreEqual(ToolPlane.Height, rect.Height, UnitTolerance);
        }

        [Test]
        public void AnUnknownCameraViewPlacesNothing()
        {
            FlatRect rect;
            Assert.IsFalse(ToolPlane.TryPlace(Box(0.5f, 0.5f, 0.2f, 0.1f), default(CameraView), out rect));
            float x, y;
            ToolPlane.Aim(default(CameraView), out x, out y);
            Assert.AreEqual(0.5f, x);
            Assert.AreEqual(0.5f, y);
        }
    }
}
