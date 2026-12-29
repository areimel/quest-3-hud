using System.IO;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ThemeTokensTests
    {
        // EditMode tests run with the project root as the working directory.
        private const string ThemeFolder = "Assets/Hud/Resources/hud/themes";

        private static ThemeTokens Extreme(float v)
        {
            return new ThemeTokens
            {
                RailWidth = v, RailOpacity = v, HaloWidth = v, HaloOpacity = v,
                RailTaper = v, RailBreak = v, RailSkew = v, RailIdle = v, PatchFeather = v,
                PatchOpacity = v, PatchOpacityBright = v, GlowStrength = v,
                SizeCaption = v, SizeBody = v, SizeValue = v, SizeHero = v,
                ControlHeight = v, RowHeight = v, Gap = v, AlertSeconds = v
            };
        }

        [Test]
        public void Clamp_RaisesValuesToTheirMinimums()
        {
            var t = Extreme(-100f);

            t.Clamp();

            Assert.AreEqual(1f, t.RailWidth);
            Assert.AreEqual(0.2f, t.RailOpacity);
            Assert.AreEqual(0f, t.RailTaper);
            Assert.AreEqual(4f, t.RailBreak);
            Assert.AreEqual(-60f, t.RailSkew);
            Assert.AreEqual(0f, t.RailIdle);
            Assert.AreEqual(8f, t.PatchFeather);
            Assert.AreEqual(0f, t.HaloWidth);
            Assert.AreEqual(0f, t.HaloOpacity);
            Assert.AreEqual(0f, t.PatchOpacity);
            Assert.AreEqual(0.4f, t.PatchOpacityBright);
            Assert.AreEqual(0f, t.GlowStrength);
            Assert.AreEqual(14f, t.SizeCaption);
            Assert.AreEqual(14f, t.SizeBody);
            Assert.AreEqual(20f, t.SizeValue);
            Assert.AreEqual(32f, t.SizeHero);
            Assert.AreEqual(30f, t.ControlHeight);
            Assert.AreEqual(20f, t.RowHeight);
            Assert.AreEqual(2f, t.Gap);
            Assert.AreEqual(2f, t.AlertSeconds);
        }

        [Test]
        public void Clamp_LowersValuesToTheirMaximums()
        {
            var t = Extreme(1000f);

            t.Clamp();

            Assert.AreEqual(4f, t.RailWidth);
            Assert.AreEqual(1f, t.RailOpacity);
            Assert.AreEqual(120f, t.RailTaper);
            Assert.AreEqual(60f, t.RailBreak);
            Assert.AreEqual(60f, t.RailSkew);
            Assert.AreEqual(0.6f, t.RailIdle);
            Assert.AreEqual(60f, t.PatchFeather);
            Assert.AreEqual(0.4f, t.HaloWidth);
            Assert.AreEqual(1f, t.HaloOpacity);
            Assert.AreEqual(0.8f, t.PatchOpacity);
            Assert.AreEqual(0.95f, t.PatchOpacityBright);
            Assert.AreEqual(1f, t.GlowStrength);
            Assert.AreEqual(20f, t.SizeCaption);
            Assert.AreEqual(24f, t.SizeBody);
            Assert.AreEqual(36f, t.SizeValue);
            Assert.AreEqual(60f, t.SizeHero);
            Assert.AreEqual(44f, t.ControlHeight);
            Assert.AreEqual(36f, t.RowHeight);
            Assert.AreEqual(12f, t.Gap);
            Assert.AreEqual(30f, t.AlertSeconds);
        }

        [TestCase(0.1f)]
        [TestCase(0.7f)]
        [TestCase(0.85f)]
        [TestCase(0.96f)]
        [TestCase(1f)]
        [TestCase(1.4f)]
        public void Size_NeverFallsBelowTheFloor(float fontScale)
        {
            var t = Extreme(0f);
            t.FontScale = fontScale;

            t.Clamp();

            foreach (TextRole role in new[] { TextRole.Caption, TextRole.Body, TextRole.Value, TextRole.Hero })
                Assert.GreaterOrEqual(t.Size(role), 14f, role.ToString());
            Assert.GreaterOrEqual(t.SizeCaption * t.FontScale, 13.999f);
        }

        [Test]
        public void Size_ScalesEachRole()
        {
            var t = new ThemeTokens { FontScale = 1.2f };

            t.Clamp();

            Assert.AreEqual(14f * 1.2f, t.Size(TextRole.Caption), 0.001f);
            Assert.AreEqual(17f * 1.2f, t.Size(TextRole.Body), 0.001f);
            Assert.AreEqual(26f * 1.2f, t.Size(TextRole.Value), 0.001f);
            Assert.AreEqual(44f * 1.2f, t.Size(TextRole.Hero), 0.001f);
        }

        [Test]
        public void Json_WithoutTheNewKeys_LoadsTheDefaults()
        {
            const string old = "{\"id\":\"old\",\"name\":\"Old\",\"primary\":\"#63D8FF\",\"backplate\":\"#0B1C2C\","
                + "\"fontScale\":1.0,\"backplateOpacity\":0.78,\"corner\":\"Rounded\",\"enter\":\"Sequence\"}";

            var t = new ThemeStore(new[] { old }).Get("old");

            Assert.AreEqual("#8FD6D0", t.Rail);
            Assert.AreEqual("#F2B65A", t.Live);
            Assert.AreEqual("#0E1A1E", t.Halo);
            Assert.AreEqual(1.6f, t.RailWidth);
            Assert.AreEqual(0.7f, t.RailOpacity);
            Assert.AreEqual(40f, t.RailTaper);
            Assert.AreEqual(12f, t.RailBreak);
            Assert.AreEqual(0f, t.RailSkew);
            Assert.AreEqual(0.35f, t.RailIdle);
            Assert.AreEqual(34f, t.PatchFeather);
            Assert.AreEqual(RailDetail.Echo, t.RailDetail);
            Assert.AreEqual(0.2f, t.HaloWidth);
            Assert.AreEqual(0.85f, t.HaloOpacity);
            Assert.AreEqual(0.4f, t.PatchOpacity);
            Assert.AreEqual(0.8f, t.PatchOpacityBright);
            Assert.AreEqual(0.25f, t.GlowStrength);
            Assert.AreEqual(14f, t.SizeCaption);
            Assert.AreEqual(17f, t.SizeBody);
            Assert.AreEqual(26f, t.SizeValue);
            Assert.AreEqual(44f, t.SizeHero);
            Assert.AreEqual(30f, t.ControlHeight);
            Assert.AreEqual(24f, t.RowHeight);
            Assert.AreEqual(6f, t.Gap);
            Assert.AreEqual(8f, t.AlertSeconds);
        }

        [Test]
        public void ShippedThemes_ParseWithDistinctRolesAndValidColours()
        {
            string[] files = Directory.GetFiles(ThemeFolder, "*.json");
            Assert.GreaterOrEqual(files.Length, 3);

            foreach (string file in files)
            {
                ThemeTokens t;
                Assert.IsTrue(HudJson.TryRead(File.ReadAllText(file), out t), file);
                Assert.IsNotEmpty(t.Id, file);
                StringAssert.AreNotEqualIgnoringCase(t.Primary, t.Live, file);
                StringAssert.AreNotEqualIgnoringCase(t.Accent, t.Muted, file);

                foreach (string hex in new[] { t.Primary, t.Accent, t.Backplate, t.Alert, t.Text, t.Muted, t.Rail, t.Live, t.Halo })
                {
                    float r, g, b, a;
                    Assert.IsTrue(HexColor.TryParse(hex, out r, out g, out b, out a), file + ": " + hex);
                }
            }
        }
    }
}
