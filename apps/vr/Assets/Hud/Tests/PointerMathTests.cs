using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>The sizes of the pointer's landing dot and ray.</summary>
    public sealed class PointerMathTests
    {
        [Test]
        public void CursorDiameter_Is_About_12mm_At_1m()
        {
            Assert.AreEqual(0.0122f, PointerMath.CursorDiameter(1f), 0.0003f);
        }

        [Test]
        public void CursorDiameter_Scales_With_Distance()
        {
            Assert.AreEqual(2f * PointerMath.CursorDiameter(0.8f), PointerMath.CursorDiameter(1.6f), 1e-5f);
        }

        [Test]
        public void CursorDiameter_Is_Clamped()
        {
            Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(0.01f));
            Assert.AreEqual(PointerMath.MaxCursorMetres, PointerMath.CursorDiameter(50f));
            Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(float.NaN));
            Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(-1f));
        }

        [Test]
        public void PressScale_Runs_From_1_To_083()
        {
            Assert.AreEqual(1f, PointerMath.PressScale(0f));
            Assert.AreEqual(0.83f, PointerMath.PressScale(1f), 1e-5f);
            Assert.AreEqual(0.83f, PointerMath.PressScale(7f), 1e-5f);
            Assert.AreEqual(1f, PointerMath.PressScale(float.NaN));
        }

        [Test]
        public void CursorAlpha_Follows_Target()
        {
            Assert.AreEqual(0f, PointerMath.CursorAlpha(PointerTarget.None));
            Assert.AreEqual(PointerMath.GlassCursorAlpha, PointerMath.CursorAlpha(PointerTarget.Glass));
            Assert.AreEqual(1f, PointerMath.CursorAlpha(PointerTarget.Control));
        }

        [Test]
        public void Hand_Stub_Is_Shorter()
        {
            Assert.Less(PointerMath.StubLength(true), PointerMath.StubLength(false));
        }
    }
}
