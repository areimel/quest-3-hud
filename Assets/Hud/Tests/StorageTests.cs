using System;
using System.IO;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class StorageTests
    {
        private string root;
        private string userDir;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "hud-tests-" + Guid.NewGuid().ToString("N"));
            userDir = Path.Combine(root, "profiles");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        private static string Shipped(string id, string name)
        {
            var p = new Profile { Id = id, Name = name };
            p.Slots[SlotId.TopLeft] = new WidgetPlacement { Widget = "clock" };
            return HudJson.Write(p);
        }

        private static string[] Defaults()
        {
            // Deliberately not alphabetical, so shipped order is distinguishable from sorted order.
            return new[] { Shipped("zulu", "Zulu"), Shipped("alpha", "Alpha") };
        }

        private ProfileStore Store() { return new ProfileStore(Defaults(), userDir); }

        [Test]
        public void Json_RoundTripsAProfile_WithReadableNames()
        {
            var p = new Profile { Id = "p", Name = "P", ThemeId = "ember" };
            p.Follow.Mode = FollowMode.RoomPinned;
            p.Slots[SlotId.TopLeft] = new WidgetPlacement { Widget = "notes" };
            p.Slots[SlotId.TopLeft].Options["List"] = "Bench";

            string json = HudJson.Write(p);
            Profile back;
            Assert.IsTrue(HudJson.TryRead(json, out back));

            StringAssert.Contains("\"TopLeft\"", json);
            StringAssert.Contains("\"themeId\"", json);
            StringAssert.Contains("\"RoomPinned\"", json);
            StringAssert.Contains("\"List\"", json);
            Assert.AreEqual("ember", back.ThemeId);
            Assert.AreEqual(FollowMode.RoomPinned, back.Follow.Mode);
            Assert.AreEqual("notes", back.At(SlotId.TopLeft).Widget);
            Assert.AreEqual("Bench", back.At(SlotId.TopLeft).Option("List", "x"));
        }

        [Test]
        public void Json_IgnoresUnknownMembers()
        {
            Profile p;
            Assert.IsTrue(HudJson.TryRead("{\"id\":\"p\",\"future\":{\"a\":1},\"follow\":{\"extra\":2}}", out p));
            Assert.AreEqual("p", p.Id);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("null")]
        [TestCase("{ not json")]
        [TestCase("[1,2]")]
        [TestCase("{\"follow\":{\"mode\":\"Sideways\"}}")]
        public void Json_BadInput_ReturnsFalse(string json)
        {
            Profile p;
            Assert.IsFalse(HudJson.TryRead(json, out p));
            Assert.IsNull(p);
        }

        [Test]
        public void Json_FileRoundTrip_CreatesFoldersAndOverwrites()
        {
            string path = Path.Combine(userDir, "p.json");
            Profile back;
            Assert.IsFalse(HudJson.TryReadFile(path, out back));

            Assert.IsTrue(HudJson.TryWriteFile(path, new Profile { Id = "p", Name = "One" }));
            Assert.IsTrue(HudJson.TryWriteFile(path, new Profile { Id = "p", Name = "Two" }));
            Assert.IsTrue(HudJson.TryReadFile(path, out back));

            Assert.AreEqual("Two", back.Name);
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [Test]
        public void Profiles_KeepShippedOrder_WithAndWithoutAUserFolder()
        {
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, Store().Ids);
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, new ProfileStore(Defaults(), null).Ids);
        }

        [Test]
        public void Profiles_GetAndNext()
        {
            var store = Store();

            Assert.AreEqual("alpha", store.Get("ALPHA").Id);
            Assert.AreEqual("zulu", store.Get("nope").Id);
            Assert.AreEqual("zulu", store.Get(null).Id);
            Assert.AreEqual("alpha", store.Next("zulu"));
            Assert.AreEqual("zulu", store.Next("alpha"));
            Assert.IsTrue(store.IsShipped("alpha"));
            Assert.IsFalse(store.IsShipped(null));
        }

        [Test]
        public void Profiles_SavedEditOfAShippedProfile_SurvivesReload()
        {
            var store = Store();
            var p = store.Get("alpha");
            p.Slots[SlotId.Right] = new WidgetPlacement { Widget = "timer" };

            Assert.IsTrue(store.Save(p));
            var reloaded = Store();

            Assert.AreEqual("timer", reloaded.Get("alpha").At(SlotId.Right).Widget);
            Assert.IsTrue(reloaded.IsShipped("alpha"));
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, reloaded.Ids);
        }

        [Test]
        public void Profiles_Reset_RestoresTheShippedArrangementAndRemovesTheFile()
        {
            var store = Store();
            var p = store.Get("alpha");
            p.Clear(SlotId.TopLeft);
            store.Save(p);
            string path = Path.Combine(userDir, "alpha.json");
            Assert.IsTrue(File.Exists(path));

            Assert.IsTrue(store.Reset("alpha"));

            Assert.AreEqual("clock", store.Get("alpha").At(SlotId.TopLeft).Widget);
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual("clock", Store().Get("alpha").At(SlotId.TopLeft).Widget);
        }

        [Test]
        public void Profiles_Duplicate_MakesIndependentCopiesWithUniqueIds()
        {
            var store = Store();

            var first = store.Duplicate("alpha", null);
            var second = store.Duplicate("alpha", null);
            first.Clear(SlotId.TopLeft);

            Assert.AreEqual("Alpha copy", first.Name);
            Assert.AreNotEqual(first.Id, second.Id);
            Assert.IsFalse(store.IsShipped(first.Id));
            Assert.IsNotNull(store.Get("alpha").At(SlotId.TopLeft));
            var reloaded = Store();
            Assert.AreEqual(4, reloaded.Ids.Count);
            Assert.AreEqual("clock", reloaded.Get(second.Id).At(SlotId.TopLeft).Widget);
        }

        [Test]
        public void Profiles_Reset_RefusesWearerProfiles()
        {
            var store = Store();
            var copy = store.Duplicate("alpha", "Mine");

            Assert.IsFalse(store.Reset(copy.Id));
            Assert.IsFalse(store.Reset(null));
            Assert.AreEqual("Mine", store.Get(copy.Id).Name);
        }

        [Test]
        public void Profiles_Rename_TrimsAndPersists()
        {
            var store = Store();

            Assert.IsTrue(store.Rename("alpha", "  Soldering  "));
            Assert.IsFalse(store.Rename("alpha", "  "));
            Assert.IsFalse(store.Rename("nope", "X"));
            Assert.IsFalse(store.Rename(null, "X"));

            Assert.AreEqual("Soldering", Store().Get("alpha").Name);
        }

        [Test]
        public void Profiles_Delete_RemovesOnlyWearerProfiles()
        {
            var store = Store();
            var copy = store.Duplicate("alpha", "Mine");

            Assert.IsFalse(store.Delete("alpha"));
            Assert.IsFalse(store.Delete("nope"));
            Assert.IsTrue(store.Delete(copy.Id));

            Assert.IsFalse(File.Exists(Path.Combine(userDir, copy.Id + ".json")));
            CollectionAssert.AreEqual(new[] { "zulu", "alpha" }, Store().Ids);
        }

        [Test]
        public void Profiles_Delete_KeepsTheLastOne()
        {
            var store = new ProfileStore(new string[0], null);
            CollectionAssert.AreEqual(new[] { "default" }, store.Ids);
            Assert.IsFalse(store.Delete("default"));

            var copy = store.Duplicate("default", "Mine");
            Assert.IsTrue(store.Delete("default"));
            Assert.IsFalse(store.Delete(copy.Id));
        }

        [Test]
        public void Profiles_SkipBadDefaults()
        {
            var store = new ProfileStore(new[] { "{ nope", "{}", Shipped("alpha", "Alpha") }, null);
            CollectionAssert.AreEqual(new[] { "alpha" }, store.Ids);
        }

        [Test]
        public void Themes_KeepOrder_FallBackAndWrap()
        {
            var store = new ThemeStore(new[] { "{\"id\":\"b\",\"name\":\"Bee\"}", "bad", "{\"id\":\"a\"}", "{\"id\":\"B\"}" });

            CollectionAssert.AreEqual(new[] { "b", "a" }, store.Ids);
            Assert.AreEqual("a", store.Get("A").Name);
            Assert.AreEqual("Bee", store.Get("nope").Name);
            Assert.AreEqual("Bee", store.Get(null).Name);
            Assert.AreEqual("a", store.Next("b"));
            Assert.AreEqual("b", store.Next("a"));
        }

        [Test]
        public void Themes_Empty_ProvidesAegis()
        {
            var store = new ThemeStore(new string[0]);

            CollectionAssert.AreEqual(new[] { "aegis" }, store.Ids);
            Assert.AreEqual("Aegis", store.Get("aegis").Name);
            Assert.AreEqual("aegis", store.Next("aegis"));
        }

        [Test]
        public void Themes_ClampValues()
        {
            var t = new ThemeStore(new[] { "{\"id\":\"x\",\"backplateOpacity\":0,\"strokeWidth\":99,\"cornerRadius\":-1,"
                + "\"fontScale\":9,\"enterSeconds\":9,\"enterStaggerSeconds\":-1,\"barSegments\":99}" }).Get("x");

            Assert.AreEqual(0.3f, t.BackplateOpacity);
            Assert.AreEqual(6f, t.StrokeWidth);
            Assert.AreEqual(0f, t.CornerRadius);
            Assert.AreEqual(1.4f, t.FontScale);
            Assert.AreEqual(2f, t.EnterSeconds);
            Assert.AreEqual(0f, t.EnterStaggerSeconds);
            Assert.AreEqual(40, t.BarSegments);
        }

        [TestCase("#F80", 255, 136, 0, 255)]
        [TestCase("#63D8FF", 99, 216, 255, 255)]
        [TestCase("#63d8ff80", 99, 216, 255, 128)]
        [TestCase("63D8FF", 99, 216, 255, 255)]
        public void HexColor_Parses(string hex, int er, int eg, int eb, int ea)
        {
            float r, g, b, a;
            Assert.IsTrue(HexColor.TryParse(hex, out r, out g, out b, out a));
            Assert.AreEqual(er / 255f, r, 0.0001f);
            Assert.AreEqual(eg / 255f, g, 0.0001f);
            Assert.AreEqual(eb / 255f, b, 0.0001f);
            Assert.AreEqual(ea / 255f, a, 0.0001f);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("#")]
        [TestCase("#12")]
        [TestCase("#1234")]
        [TestCase("#1234567")]
        [TestCase("#GGGGGG")]
        public void HexColor_RejectsBadInput(string hex)
        {
            float r, g, b, a;
            Assert.IsFalse(HexColor.TryParse(hex, out r, out g, out b, out a));
        }

        [Test]
        public void AppState_Normalise_RepairsNullsAndClamps()
        {
            var s = new AppState { Version = 0, ActiveProfileId = "", Brightness = 0f, Timer = null, Notes = null, Weather = null };

            s.Normalise();

            Assert.AreEqual(AppState.CurrentVersion, s.Version);
            Assert.AreEqual("workbench", s.ActiveProfileId);
            Assert.AreEqual(0.3f, s.Brightness);
            Assert.IsNotNull(s.Timer);
            Assert.IsNotNull(s.Weather);
            Assert.Greater(s.Notes.Lists.Count, 0);

            s.Brightness = 5f;
            s.Notes = new NotesBook();
            s.Normalise();
            Assert.AreEqual(1f, s.Brightness);
            Assert.Greater(s.Notes.Lists.Count, 0);
        }

        [Test]
        public void AppState_RoundTripsThroughJson()
        {
            var s = new AppState { ActiveProfileId = "alpha", Use24Hour = false, Brightness = 0.5f };
            s.Timer.Mode = TimerMode.Pomodoro;
            s.Timer.AnchorUtcMs = 1700000000000L;
            s.Notes.GetOrCreate("Extra").Lines.Add(new NoteLine { Text = "flux", IsCheckbox = true, Done = true });
            s.Weather.PlaceName = "Oslo";
            s.Weather.Unit = TemperatureUnit.Fahrenheit;

            AppState back;
            Assert.IsTrue(HudJson.TryRead(HudJson.Write(s), out back));

            Assert.AreEqual("alpha", back.ActiveProfileId);
            Assert.IsFalse(back.Use24Hour);
            Assert.AreEqual(0.5f, back.Brightness);
            Assert.AreEqual(TimerMode.Pomodoro, back.Timer.Mode);
            Assert.AreEqual(1700000000000L, back.Timer.AnchorUtcMs);
            Assert.AreEqual(s.Notes.Lists.Count, back.Notes.Lists.Count);
            Assert.IsTrue(back.Notes.GetOrCreate("Extra").Lines[0].Done);
            Assert.AreEqual("Oslo", back.Weather.PlaceName);
            Assert.AreEqual(TemperatureUnit.Fahrenheit, back.Weather.Unit);
            Assert.IsNull(back.WeatherCache);
        }
    }
}
