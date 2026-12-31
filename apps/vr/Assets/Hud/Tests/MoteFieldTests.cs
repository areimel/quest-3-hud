using System;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class MoteFieldTests
    {
        private const float Frame = 1f / 72f;

        private static MoteField Field(int count, int seed = 7)
        {
            var field = new MoteField(seed);
            field.SetCount(count);
            return field;
        }

        [TestCase(-3, 0)]
        [TestCase(0, 0)]
        [TestCase(5, 5)]
        [TestCase(100, MoteField.MaxMotes)]
        public void SetCount_IsRespected(int wanted, int expected)
        {
            Assert.AreEqual(expected, Field(wanted).Count);
        }

        [Test]
        public void MotesAndSparks_NeverEnterTheClearCentre()
        {
            var field = Field(MoteField.MaxMotes);
            for (int step = 0; step < 3000; step++)
            {
                if (step % 100 == 0) field.Spark(1f);
                field.Step(0.05f);
                for (int i = 0; i < field.Count; i++) AssertOutsideCentre(field.GetMote(i));
                for (int i = 0; i < field.SparkCount; i++) AssertOutsideCentre(field.GetSpark(i));
            }
        }

        [Test]
        public void Motes_DriftSlowly()
        {
            var field = Field(MoteField.MaxMotes);
            var before = new Mote[field.Count];
            for (int step = 0; step < 1000; step++)
            {
                for (int i = 0; i < field.Count; i++) before[i] = field.GetMote(i);
                field.Step(0.05f);
                for (int i = 0; i < field.Count; i++)
                {
                    Mote after = field.GetMote(i);
                    if (after.Serial != before[i].Serial) continue;
                    double moved = Math.Sqrt(Math.Pow(after.Yaw - before[i].Yaw, 2) + Math.Pow(after.Pitch - before[i].Pitch, 2));
                    Assert.LessOrEqual(moved, MoteField.MaxDrift * 0.05f + 1e-4f);
                }
            }
        }

        [Test]
        public void Sparks_Expire()
        {
            var field = Field(0);
            field.Spark(1f);
            Assert.Greater(field.SparkCount, 0);
            Assert.LessOrEqual(field.SparkCount, MoteField.MaxSparks);
            for (int step = 0; step < 9; step++) field.Step(MoteField.MaxStep);
            Assert.AreEqual(0, field.SparkCount);
        }

        [Test]
        public void Spark_WithNoStrength_DoesNothing()
        {
            var field = Field(0);
            field.Spark(0f);
            field.Spark(float.NaN);
            Assert.AreEqual(0, field.SparkCount);
        }

        [Test]
        public void Step_ClampsALargeOrBadDelta()
        {
            var field = Field(8);
            var clamped = Field(8);
            field.Step(3600f);
            field.Step(float.NaN);
            field.Step(-1f);
            clamped.Step(MoteField.MaxStep);
            AssertSame(clamped, field);
        }

        [Test]
        public void SameSeed_GivesTheSameMotion()
        {
            var first = Field(12);
            var second = Field(12);
            first.Spark(0.5f);
            second.Spark(0.5f);
            for (int step = 0; step < 20; step++)
            {
                first.Step(Frame);
                second.Step(Frame);
            }
            AssertSame(first, second);
        }

        private static void AssertOutsideCentre(Mote mote)
        {
            Assert.Greater(MoteField.Radius(mote.Yaw, mote.Pitch), 1f);
            Assert.GreaterOrEqual(mote.Alpha, 0f);
            Assert.LessOrEqual(mote.Alpha, 1f);
        }

        private static void AssertSame(MoteField expected, MoteField actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            Assert.AreEqual(expected.SparkCount, actual.SparkCount);
            for (int i = 0; i < expected.Count; i++) Assert.AreEqual(expected.GetMote(i), actual.GetMote(i));
            for (int i = 0; i < expected.SparkCount; i++) Assert.AreEqual(expected.GetSpark(i), actual.GetSpark(i));
        }
    }
}
