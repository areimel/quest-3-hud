using System;
using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class SlotLayoutTests
    {
        private const float Eps = 0.0001f;

        private static SlotId[] Ids()
        {
            return (SlotId[])Enum.GetValues(typeof(SlotId));
        }

        [Test]
        public void EverySlotId_HasExactlyOneSpec()
        {
            Assert.AreEqual(Ids().Length, SlotLayout.All.Count);
            foreach (var id in Ids())
            {
                Assert.AreEqual(1, SlotLayout.All.Count(s => s.Id == id), id.ToString());
                Assert.AreEqual(id, SlotLayout.Get(id).Id);
            }
        }

        [Test]
        public void Get_UnknownId_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SlotLayout.Get((SlotId)99));
        }

        [Test]
        public void EverySlot_StaysInsideTheComfortZone()
        {
            foreach (var s in SlotLayout.All)
            {
                string name = s.Id.ToString();
                Assert.That(s.YawDegrees - s.WidthDegrees / 2f, Is.GreaterThanOrEqualTo(-32f), name + " left edge");
                Assert.That(s.YawDegrees + s.WidthDegrees / 2f, Is.LessThanOrEqualTo(32f), name + " right edge");
                Assert.That(s.PitchDegrees + s.HeightDegrees / 2f, Is.LessThanOrEqualTo(10.5f), name + " top edge");
                Assert.That(s.PitchDegrees - s.HeightDegrees / 2f, Is.GreaterThanOrEqualTo(-30.5f), name + " bottom edge");
            }
        }

        [Test]
        public void NoTwoSlots_Overlap()
        {
            for (int i = 0; i < SlotLayout.All.Count; i++)
            {
                for (int j = i + 1; j < SlotLayout.All.Count; j++)
                {
                    SlotSpec a = SlotLayout.All[i], b = SlotLayout.All[j];
                    bool yaw = Math.Abs(a.YawDegrees - b.YawDegrees) < (a.WidthDegrees + b.WidthDegrees) / 2f;
                    bool pitch = Math.Abs(a.PitchDegrees - b.PitchDegrees) < (a.HeightDegrees + b.HeightDegrees) / 2f;
                    Assert.IsFalse(yaw && pitch, a.Id + " overlaps " + b.Id);
                }
            }
        }

        [TestCase(SlotId.TopLeft, SlotId.TopRight)]
        [TestCase(SlotId.Left, SlotId.Right)]
        [TestCase(SlotId.BottomLeft, SlotId.BottomRight)]
        public void LeftAndRightSlots_Mirror(SlotId leftId, SlotId rightId)
        {
            SlotSpec l = SlotLayout.Get(leftId), r = SlotLayout.Get(rightId);
            Assert.Less(l.YawDegrees, 0f);
            Assert.AreEqual(-l.YawDegrees, r.YawDegrees, Eps);
            Assert.AreEqual(l.PitchDegrees, r.PitchDegrees, Eps);
            Assert.AreEqual(l.WidthDegrees, r.WidthDegrees, Eps);
            Assert.AreEqual(l.HeightDegrees, r.HeightDegrees, Eps);
            Assert.AreEqual(l.Size, r.Size);
        }

        [Test]
        public void CentreSlots_SitOnTheCentreLine()
        {
            Assert.AreEqual(0f, SlotLayout.Get(SlotId.TopCenter).YawDegrees);
            Assert.AreEqual(0f, SlotLayout.Get(SlotId.BottomCenter).YawDegrees);
        }

        [TestCase(SlotSize.Corner, SlotId.TopLeft, true)]
        [TestCase(SlotSize.Corner, SlotId.Left, false)]
        [TestCase(SlotSize.Edge, SlotId.Right, true)]
        [TestCase(SlotSize.Strip, SlotId.BottomCenter, true)]
        [TestCase(SlotSize.Strip, SlotId.BottomRight, false)]
        [TestCase(SlotSize.Corner | SlotSize.Strip, SlotId.TopCenter, true)]
        [TestCase(SlotSize.Corner | SlotSize.Strip, SlotId.Right, false)]
        [TestCase(SlotSize.None, SlotId.TopLeft, false)]
        public void Fits_ChecksTheSupportedFlags(SlotSize supported, SlotId slot, bool expected)
        {
            Assert.AreEqual(expected, SlotLayout.Fits(supported, slot));
        }

        [Test]
        public void Fits_Any_AcceptsEverySlot()
        {
            foreach (var id in Ids()) Assert.IsTrue(SlotLayout.Fits(SlotSize.Any, id), id.ToString());
        }

        [TestCase(0f, 1f, 0f)]
        [TestCase(90f, 1f, 2f)]
        [TestCase(90f, 2.5f, 5f)]
        [TestCase(60f, 1f, 1.1547005f)]
        public void ArcLength_KnownValues(float degrees, float distance, float expected)
        {
            Assert.AreEqual(expected, SlotLayout.ArcLength(degrees, distance), Eps);
        }

        [Test]
        public void SpecSizes_UseArcLength()
        {
            var spec = SlotLayout.Get(SlotId.TopLeft);
            Assert.AreEqual(SlotLayout.ArcLength(spec.WidthDegrees, 1.5f), spec.WidthAt(1.5f), Eps);
            Assert.AreEqual(SlotLayout.ArcLength(spec.HeightDegrees, 1.5f), spec.HeightAt(1.5f), Eps);
        }

        [TestCase(0f, 0f, 0f, 0f, 1f)]
        [TestCase(90f, 0f, 1f, 0f, 0f)]
        [TestCase(-90f, 0f, -1f, 0f, 0f)]
        [TestCase(0f, 90f, 0f, 1f, 0f)]
        public void Direction_CardinalAngles(float yaw, float pitch, float ex, float ey, float ez)
        {
            float x, y, z;
            SlotLayout.Direction(yaw, pitch, out x, out y, out z);
            Assert.AreEqual(ex, x, Eps);
            Assert.AreEqual(ey, y, Eps);
            Assert.AreEqual(ez, z, Eps);
        }

        [Test]
        public void Direction_IsAUnitVector_ForEverySlot()
        {
            foreach (var s in SlotLayout.All)
            {
                float x, y, z;
                SlotLayout.Direction(s.YawDegrees, s.PitchDegrees, out x, out y, out z);
                Assert.AreEqual(1f, x * x + y * y + z * z, Eps, s.Id.ToString());
            }
        }
    }
}
