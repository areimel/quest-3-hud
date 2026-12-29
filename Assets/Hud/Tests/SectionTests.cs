using System;
using System.Linq;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class SectionTests
    {
        private const float Eps = 0.001f;

        private static FlatRect Min(float width, float height) { return new FlatRect(0f, 0f, width, height); }

        [Test]
        public void EverySectionId_HasExactlyOneSpec()
        {
            var ids = (SectionId[])Enum.GetValues(typeof(SectionId));
            Assert.AreEqual(ids.Length, SectionLayout.All.Count);
            foreach (var id in ids) Assert.AreEqual(1, SectionLayout.All.Count(s => s.Id == id), id.ToString());
            Assert.Throws<ArgumentOutOfRangeException>(() => SectionLayout.Get((SectionId)99));
        }

        [Test]
        public void OnlyCentre_IsOverlayOnly()
        {
            foreach (var s in SectionLayout.All) Assert.AreEqual(s.Id == SectionId.Centre, s.OverlayOnly, s.Id.ToString());
        }

        [TestCase(0.6f)]
        [TestCase(0.8f)]
        [TestCase(1f)]
        public void EveryReadableSection_StaysInsideTheComfortZone(float radius)
        {
            foreach (var s in SectionLayout.All.Where(x => !x.OverlayOnly))
            {
                foreach (float u in new[] { s.Rect.Left, s.Rect.Right })
                {
                    foreach (float v in new[] { s.Rect.Bottom, s.Rect.Top })
                    {
                        float yaw, pitch;
                        VisorSurface.EyeAngles(u, v, radius, out yaw, out pitch);
                        Assert.That(yaw, Is.InRange(-27f, 27f), s.Id + " yaw");
                        Assert.That(pitch, Is.InRange(-31f, 11f), s.Id + " pitch");
                    }
                }
            }
        }

        [Test]
        public void NoTwoSections_Overlap()
        {
            for (int i = 0; i < SectionLayout.All.Count; i++)
            {
                for (int j = i + 1; j < SectionLayout.All.Count; j++)
                {
                    FlatRect a = SectionLayout.All[i].Rect, b = SectionLayout.All[j].Rect;
                    bool overlap = a.Left < b.Right && b.Left < a.Right && a.Bottom < b.Top && b.Bottom < a.Top;
                    Assert.IsFalse(overlap, SectionLayout.All[i].Id + " overlaps " + SectionLayout.All[j].Id);
                }
            }
        }

        [TestCase("TopLeft", SectionId.TopLeft)]
        [TestCase("bottomcenter", SectionId.BottomCenter)]
        [TestCase(" top-right ", SectionId.TopRight)]
        [TestCase("Center", SectionId.Centre)]
        public void TryParse_IsTolerant(string name, SectionId expected)
        {
            SectionId id;
            Assert.IsTrue(SectionLayout.TryParse(name, out id));
            Assert.AreEqual(expected, id);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Middle")]
        [TestCase("3")]
        public void TryParse_RejectsUnknownNames(string name)
        {
            SectionId id;
            Assert.IsFalse(SectionLayout.TryParse(name, out id));
        }

        [TestCase(SlotSize.Corner, SectionId.TopLeft, true)]
        [TestCase(SlotSize.Corner, SectionId.TopCenter, false)]
        [TestCase(SlotSize.Edge, SectionId.Left, true)]
        [TestCase(SlotSize.Strip, SectionId.BottomRight, false)]
        [TestCase(SlotSize.Corner | SlotSize.Strip, SectionId.TopCenter, true)]
        [TestCase(SlotSize.Corner | SlotSize.Strip, SectionId.Right, false)]
        [TestCase(SlotSize.Any, SectionId.Right, true)]
        [TestCase(SlotSize.None, SectionId.TopLeft, false)]
        public void Fits_UsesTheSectionForm(SlotSize supported, SectionId section, bool expected)
        {
            Assert.AreEqual(expected, SectionLayout.Fits(supported, section));
        }

        [TestCase(SectionId.TopLeft, SectionId.TopRight)]
        [TestCase(SectionId.Left, SectionId.Right)]
        [TestCase(SectionId.BottomLeft, SectionId.BottomRight)]
        public void LeftAndRightSections_Mirror(SectionId leftId, SectionId rightId)
        {
            SectionSpec left = SectionLayout.Get(leftId), right = SectionLayout.Get(rightId);
            Assert.Less(left.Rect.X, 0f);
            Assert.AreEqual(-left.Rect.X, right.Rect.X, Eps);
            Assert.AreEqual(left.Rect.Y, right.Rect.Y, Eps);
            Assert.AreEqual(left.Rect.Width, right.Rect.Width, Eps);
            Assert.AreEqual(left.Rect.Height, right.Rect.Height, Eps);
            Assert.AreEqual(left.Form, right.Form);
        }

        [TestCase(SectionId.TopCenter)]
        [TestCase(SectionId.BottomCenter)]
        [TestCase(SectionId.Centre)]
        public void MiddleSections_SitOnTheCentreLine(SectionId id)
        {
            Assert.AreEqual(0f, SectionLayout.Get(id).Rect.X, Eps);
        }

        [Test]
        public void Arrange_OneItem_FillsTheSection()
        {
            var spec = SectionLayout.Get(SectionId.TopLeft);
            var rects = SectionFlow.Arrange(spec, new[] { Min(50f, 30f) });
            Assert.AreEqual(1, rects.Length);
            Assert.AreEqual(spec.Rect.X, rects[0].X, Eps);
            Assert.AreEqual(spec.Rect.Y, rects[0].Y, Eps);
            Assert.AreEqual(spec.Rect.Width, rects[0].Width, Eps);
            Assert.AreEqual(spec.Rect.Height, rects[0].Height, Eps);
        }

        [Test]
        public void Arrange_TwoItems_StackDownFromTheTop()
        {
            var spec = SectionLayout.Get(SectionId.TopLeft);
            var rects = SectionFlow.Arrange(spec, new[] { Min(50f, 40f), Min(60f, 30f) });
            Assert.AreEqual(spec.Rect.Top, rects[0].Top, Eps);
            Assert.AreEqual(rects[0].Bottom - SectionFlow.Gap, rects[1].Top, Eps);
            Assert.AreEqual(40f, rects[0].Height, Eps);
            Assert.AreEqual(30f, rects[1].Height, Eps);
            Assert.AreEqual(spec.Rect.Width, rects[1].Width, Eps);
        }

        [Test]
        public void Arrange_BottomSection_StacksUpward()
        {
            var spec = SectionLayout.Get(SectionId.BottomLeft);
            var rects = SectionFlow.Arrange(spec, new[] { Min(50f, 40f), Min(50f, 30f) });
            Assert.AreEqual(spec.Rect.Bottom, rects[0].Bottom, Eps);
            Assert.AreEqual(rects[0].Top + SectionFlow.Gap, rects[1].Bottom, Eps);
        }

        [Test]
        public void Arrange_Horizontal_SharesSpareWidthEqually()
        {
            var spec = SectionLayout.Get(SectionId.TopCenter);
            var rects = SectionFlow.Arrange(spec, new[] { Min(60f, 30f), Min(100f, 30f) });
            Assert.AreEqual(spec.Rect.Left, rects[0].Left, Eps);
            Assert.AreEqual(spec.Rect.Right, rects[1].Right, Eps);
            Assert.AreEqual(rects[0].Right + SectionFlow.Gap, rects[1].Left, Eps);
            Assert.AreEqual(40f, rects[1].Width - rects[0].Width, Eps);
            Assert.AreEqual(spec.Rect.Height, rects[0].Height, Eps);
        }

        [Test]
        public void Arrange_Overflow_ReturnsNull()
        {
            var spec = SectionLayout.Get(SectionId.TopLeft);
            float width = spec.Rect.Width, height = spec.Rect.Height;
            Assert.IsNull(SectionFlow.Arrange(spec, new[] { Min(width + 1f, 10f) }));
            Assert.IsNull(SectionFlow.Arrange(spec, new[] { Min(10f, height + 1f) }));
            // Each fits alone, and both would without the gap between them.
            Assert.IsNull(SectionFlow.Arrange(spec, new[] { Min(10f, height / 2f), Min(10f, height / 2f) }));
        }

        [Test]
        public void Arrange_Nothing_ReturnsEmpty()
        {
            Assert.AreEqual(0, SectionFlow.Arrange(SectionLayout.Get(SectionId.Left), new FlatRect[0]).Length);
        }

        [TestCase(0.6f)]
        [TestCase(0.8f)]
        [TestCase(1f)]
        public void MaxScale_IsTheLargestThatStaysComfortable(float radius)
        {
            float max = SectionLayout.MaxScale(radius);
            Assert.That(max, Is.GreaterThanOrEqualTo(1f), "the normal size must never be cut down");
            Assert.That(max, Is.LessThan(FollowSettings.MaxScale));
            Assert.That(WorstOvershoot(max, radius), Is.LessThanOrEqualTo(Eps));
            Assert.That(WorstOvershoot(max * 1.01f, radius), Is.GreaterThan(0f));
        }

        /// <summary>Degrees by which the worst section corner passes +/-30 yaw or +12/-32 pitch.</summary>
        private static float WorstOvershoot(float scale, float radius)
        {
            float worst = float.MinValue;
            foreach (var s in SectionLayout.All)
            {
                foreach (float u in new[] { s.Rect.Left, s.Rect.Right })
                {
                    foreach (float v in new[] { s.Rect.Bottom, s.Rect.Top })
                    {
                        float yaw, pitch;
                        VisorSurface.EyeAngles(u * scale, v * scale, radius, out yaw, out pitch);
                        worst = Math.Max(worst, Math.Max(Math.Abs(yaw) - 30f, Math.Max(pitch - 12f, -32f - pitch)));
                    }
                }
            }
            return worst;
        }

        [Test]
        public void Bounds_EncloseEverySectionWithTheMargin()
        {
            FlatRect bounds = SectionLayout.Bounds(10f);
            Assert.AreEqual(SectionLayout.All.Min(s => s.Rect.Left) - 10f, bounds.Left, Eps);
            Assert.AreEqual(SectionLayout.All.Max(s => s.Rect.Right) + 10f, bounds.Right, Eps);
            Assert.AreEqual(SectionLayout.All.Min(s => s.Rect.Bottom) - 10f, bounds.Bottom, Eps);
            Assert.AreEqual(SectionLayout.All.Max(s => s.Rect.Top) + 10f, bounds.Top, Eps);
        }
    }
}
