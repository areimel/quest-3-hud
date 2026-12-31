using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    public sealed class HudDocumentsTests
    {
        const long Offset = 5000;

        // The examples of protocol.md section 5.
        const string ProfileExample = @"{
  ""version"": 2, ""id"": ""desk"", ""name"": ""Desk"", ""themeId"": ""phosphor"",
  ""follow"": { ""mode"": ""RoomPinned"", ""swayStrength"": 1, ""deadZoneDegrees"": 30, ""pitchDeadZoneDegrees"": 15,
    ""easeSeconds"": 0.4, ""distance"": 1, ""scale"": 1 },
  ""groups"": [
    { ""id"": ""g-topright"", ""section"": ""TopRight"", ""widgets"": [ { ""widget"": ""timers"", ""options"": { ""mode"": ""Pomodoro"" } } ] },
    { ""id"": ""g-right"", ""section"": ""Right"", ""widgets"": [ { ""widget"": ""notes"", ""options"": { ""list"": ""To-do"" } } ] }
  ] }";

        const string NotesExample = @"{ ""id"": ""to-do"", ""name"": ""To-do"", ""lines"": [
  { ""text"": ""Reply to messages"", ""isCheckbox"": true, ""done"": false },
  { ""text"": ""Top task first"", ""isCheckbox"": false, ""done"": false } ] }";

        const string TimerExample = @"{ ""mode"": ""Countdown"", ""running"": true, ""durationMs"": 600000,
  ""anchorUtcMs"": 1798675200000, ""accumulatedMs"": 0, ""label"": ""Glue"", ""phase"": ""Work"", ""workMs"": 1500000,
  ""breakMs"": 300000, ""completedPomodoros"": 0, ""alertPending"": false, ""alertDueUtcMs"": 0 }";

        const string WeatherExample = @"{ ""placeName"": ""Leeds, England, United Kingdom"", ""latitude"": 53.79648,
  ""longitude"": -1.54785, ""hasLocation"": true, ""unit"": ""Celsius"" }";

        const string PrefsExample = @"{ ""activeProfileId"": ""workbench"", ""use24Hour"": true, ""brightness"": 1,
  ""effectsEnabled"": true, ""soundEnabled"": true, ""brightRoom"": false, ""visor"": { ""curveRadius"": 0.8 },
  ""glow"": ""Low"", ""displayTexture"": ""Off"", ""glass"": ""Low"", ""motes"": ""Full"" }";

        const string ScanId = "3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b";

        const string ScanExample = @"{ ""id"": ""3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b"", ""savedUtcMs"": 1798675100000,
  ""label"": ""scissors"", ""confidence"": 0.87, ""distanceMetres"": 0.62,
  ""description"": { ""name"": ""Scissors"", ""category"": ""Hand tool"",
    ""summary"": ""General-purpose scissors with plastic handles."", ""details"": [""Stainless steel blades""] },
  ""notes"": ""Left drawer.\nNeeds sharpening."", ""tags"": [""tool"", ""bench""],
  ""picture"": { ""sha256"": ""75dc4d75228f62d8d9f134cef2af43d444a0bbbc3a103709aa1c8476c8f19412"", ""bytes"": 48211 } }";

        [Test]
        public void ANullOptionCountsAsAbsent()
        {
            JObject body = Parse(ProfileExample);
            var options = (JObject)body["groups"][0]["widgets"][0]["options"];
            options["gone"] = JValue.CreateNull();
            for (int i = 1; i < LinkLimits.MaxOptions; i++) options["k" + i] = "v";   // the most allowed
            Profile read = Value(HudDocuments.ReadProfile("profile/desk", body, null, null));
            Assert.IsFalse(read.Groups[0].Widgets[0].Options.ContainsKey("gone"));
            Assert.AreEqual(LinkLimits.MaxOptions, read.Groups[0].Widgets[0].Options.Count);
        }

        static JObject Parse(string json)
        {
            JObject body;
            Assert.IsTrue(LinkMessages.TryParseObject(json, out body));
            return body;
        }

        /// <summary>The same fields and values; 1 and 1.0 are the same number.</summary>
        static void AssertSame(JToken expected, JToken actual, string path = "body")
        {
            Assert.IsNotNull(actual, path);
            if (expected is JObject map)
            {
                var other = (JObject)actual;
                CollectionAssert.AreEquivalent(map.Properties().Select(p => p.Name),
                    other.Properties().Select(p => p.Name), path);
                foreach (var pair in map) AssertSame(pair.Value, other[pair.Key], path + "." + pair.Key);
            }
            else if (expected is JArray array)
            {
                var other = (JArray)actual;
                Assert.AreEqual(array.Count, other.Count, path);
                for (int i = 0; i < array.Count; i++) AssertSame(array[i], other[i], path + "[" + i + "]");
            }
            else if (expected.Type == JTokenType.Integer || expected.Type == JTokenType.Float)
                Assert.AreEqual((double)expected, (double)actual, 1e-6, path);
            else
            {
                Assert.AreEqual(expected.Type, actual.Type, path);
                Assert.AreEqual((string)expected, (string)actual, path);
            }
        }

        static T Value<T>(DocumentRead<T> read) where T : class
        {
            Assert.IsTrue(read.Ok, read.Code + " " + read.Message);
            return read.Value;
        }

        static void AssertRejected<T>(DocumentRead<T> read, string code) where T : class
        {
            Assert.AreEqual(code, read.Code, read.Message);
            Assert.IsNull(read.Value);
        }

        static Profile Desk(string page = null)
        {
            var notes = new WidgetPlacement { Widget = "notes", Options = { { "list", "To-do" } } };
            if (page != null) notes.Options["page"] = page;
            var profile = new Profile { Id = "desk", Name = "Desk", ThemeId = "phosphor" };
            profile.Groups.Add(new WidgetGroup
                { Id = "g-right", Section = "Right", Widgets = new List<WidgetPlacement> { notes } });
            profile.Normalise();
            return profile;
        }

        static ShippedProfiles Shipped() { return new ShippedProfiles(new[] { HudJson.Write(Desk()) }); }

        static HudContent Content()
        {
            var state = new AppState();
            state.Normalise();
            return new HudContent { State = state, Profiles = new List<Profile> { Desk() } };
        }

        // ---- The protocol's examples

        [Test]
        public void ProfileExampleIsReadAndWrittenBack()
        {
            Profile p = Value(HudDocuments.ReadProfile("profile/desk", Parse(ProfileExample), null, new[] { "desk" }));
            Assert.AreEqual(FollowMode.RoomPinned, p.Follow.Mode);
            AssertSame(Parse(ProfileExample), HudDocuments.Write(p));
        }

        [Test]
        public void NotesExampleIsReadAndWrittenBack()
        {
            NoteList list = Value(HudDocuments.ReadNotes("notes/to-do", Parse(NotesExample)));
            AssertSame(Parse(NotesExample), HudDocuments.Write(list));
        }

        [Test]
        public void TimerExampleIsReadAndWrittenBack()
        {
            var existing = new TimerState { DefaultModeKey = "desk/Pomodoro" };
            TimerState timer = Value(HudDocuments.ReadTimer("timer", Parse(TimerExample), existing, 0));
            Assert.AreEqual("desk/Pomodoro", timer.DefaultModeKey);
            AssertSame(Parse(TimerExample), HudDocuments.Write(timer, 0));
        }

        [Test]
        public void WeatherAndPrefsExamplesAreReadAndWrittenBack()
        {
            WeatherSettings weather = Value(HudDocuments.ReadWeather("weather", Parse(WeatherExample)));
            AssertSame(Parse(WeatherExample), HudDocuments.Write(weather));

            var state = new AppState { ActiveProfileId = "workbench", Use24Hour = false, Brightness = 0.5f };
            Value(HudDocuments.ReadPrefs("prefs", Parse(PrefsExample))).ApplyTo(state);
            AssertSame(Parse(PrefsExample), HudDocuments.WritePrefs(state));
        }

        [Test]
        public void ScanExampleIsReadAndWrittenBack()
        {
            IncomingScan scan = Value(HudDocuments.ReadScan("scan/" + ScanId, Parse(ScanExample), null));
            Assert.AreEqual("", scan.Entry.ImageFile);
            AssertSame(Parse(ScanExample), HudDocuments.Write(scan.Entry, scan.Picture));
        }

        [Test]
        public void PrefsWithoutTheEffectLevelsLeaveThemAlone()
        {
            JObject body = Parse(PrefsExample);
            foreach (string key in new[] { "glow", "displayTexture", "glass", "motes" }) body.Remove(key);
            body["glass"] = JValue.CreateNull();    // counts as absent

            var state = new AppState { Glow = EffectLevel.Off, Glass = EffectLevel.Low, Motes = EffectLevel.Full };
            Value(HudDocuments.ReadPrefs("prefs", body)).ApplyTo(state);
            Assert.AreEqual(EffectLevel.Off, state.Glow);
            Assert.AreEqual(EffectLevel.Full, state.DisplayTexture);
            Assert.AreEqual(EffectLevel.Low, state.Glass);
            Assert.AreEqual(EffectLevel.Full, state.Motes);

            JObject written = HudDocuments.WritePrefs(state);
            Assert.AreEqual("Off", (string)written["glow"]);
            Assert.AreEqual("Full", (string)written["displayTexture"]);
            Assert.AreEqual("Low", (string)written["glass"]);
            Assert.AreEqual("Full", (string)written["motes"]);
        }

        [Test]
        public void AnUnknownEffectLevelIsInvalid()
        {
            foreach (string key in new[] { "glow", "displayTexture", "glass", "motes" })
            {
                AssertRejected(HudDocuments.ReadPrefs("prefs", With(PrefsExample, key, "low")), RejectCodes.Invalid);
                AssertRejected(HudDocuments.ReadPrefs("prefs", With(PrefsExample, key, 1)), RejectCodes.Invalid);
            }
        }

        // ---- What stays on the headset

        [Test]
        public void ThePageOptionIsNotSentAndIsKeptOnApply()
        {
            Profile local = Desk("2");
            JObject body = HudDocuments.Write(local);
            Assert.IsNull(body["groups"][0]["widgets"][0]["options"]["page"]);
            Assert.AreEqual("2", local.Groups[0].Widgets[0].Options["page"], "writing changes nothing");

            Profile applied = Value(HudDocuments.ReadProfile("profile/desk", body, local, null));
            Assert.AreEqual("2", applied.Groups[0].Widgets[0].Option("page", "0"));

            body["groups"][0]["widgets"][0]["options"]["list"] = "Bench";
            applied = Value(HudDocuments.ReadProfile("profile/desk", body, local, null));
            Assert.AreEqual("0", applied.Groups[0].Widgets[0].Option("page", "0"), "another list starts over");
        }

        [Test]
        public void AnAppliedScanKeepsItsPictureFileAndItsFixedFields()
        {
            var existing = new ScanEntry { Id = ScanId, SavedUtcMs = 7, Label = "shears", ImageFile = "a.jpg" };
            IncomingScan scan = Value(HudDocuments.ReadScan("scan/" + ScanId, Parse(ScanExample), existing));
            Assert.AreEqual("a.jpg", scan.Entry.ImageFile);
            Assert.AreEqual("shears", scan.Entry.Label);
            Assert.AreEqual(7, scan.Entry.SavedUtcMs);
            Assert.AreEqual("Scissors", scan.Entry.Description.Name);
            CollectionAssert.AreEqual(new[] { "tool", "bench" }, scan.Entry.Tags);
            Assert.IsNull(HudDocuments.Write(scan.Entry, null)["imageFile"]);
        }

        [Test]
        public void TextThatLooksLikeADateStaysText()
        {
            const string date = "2026-12-30T10:00:00Z";
            JObject body = Parse(NotesExample.Replace("Top task first", date));
            NoteList list = Value(HudDocuments.ReadNotes("notes/to-do", body));
            Assert.AreEqual(date, list.Lines[1].Text);
            Assert.AreEqual(date, (string)HudDocuments.Write(list)["lines"][1]["text"]);
        }

        [Test]
        public void TimerTimesAreConvertedBothWays()
        {
            var timer = new TimerState { Running = true, AnchorUtcMs = 100000, AlertDueUtcMs = 0 };
            JObject wire = HudDocuments.Write(timer, Offset);
            Assert.AreEqual(100000 + Offset, (long)wire["anchorUtcMs"]);
            Assert.AreEqual(0, (long)wire["alertDueUtcMs"], "0 stays 0");
            Assert.IsNull(wire["defaultModeKey"]);

            TimerState back = Value(HudDocuments.ReadTimer("timer", wire, timer, Offset));
            Assert.AreEqual(100000, back.AnchorUtcMs);
            Assert.AreEqual(0, back.AlertDueUtcMs);
            Assert.AreEqual(HudDocuments.Hash(HudDocuments.Write(timer, 0)),
                HudDocuments.Hash(HudDocuments.Write(back, 0)));
        }

        // ---- Rejection

        static JObject With(string example, string property, JToken value)
        {
            JObject body = Parse(example);
            body[property] = value;
            return body;
        }

        [Test]
        public void MalformedBodiesAreInvalid()
        {
            string invalid = RejectCodes.Invalid;
            AssertRejected(HudDocuments.ReadTimer("timer", With(TimerExample, "mode", "countdown"), null, 0), invalid);
            AssertRejected(HudDocuments.ReadTimer("timer", With(TimerExample, "mode", 1), null, 0), invalid);
            AssertRejected(HudDocuments.ReadTimer("timer", With(TimerExample, "durationMs", 999), null, 0), invalid);
            AssertRejected(HudDocuments.ReadTimer("timer", With(TimerExample, "running", JValue.CreateNull()), null, 0),
                invalid);
            AssertRejected(HudDocuments.ReadWeather("weather", With(WeatherExample, "latitude", 91)), invalid);
            AssertRejected(HudDocuments.ReadPrefs("prefs", With(PrefsExample, "brightness", 0.1)), invalid);
            AssertRejected(HudDocuments.ReadPrefs("prefs", With(PrefsExample, "visor", "round")), invalid);
            AssertRejected(HudDocuments.ReadProfile("profile/desk", With(ProfileExample, "version", 3), null, null),
                invalid);
            AssertRejected(HudDocuments.ReadNotes("notes/to-do", null), invalid);

            JObject centre = Parse(ProfileExample);
            centre["groups"][0]["section"] = "Centre";
            AssertRejected(HudDocuments.ReadProfile("profile/desk", centre, null, null), invalid);
        }

        [Test]
        public void OverLimitBodiesAreRefusedByCode()
        {
            var lines = new JArray(Enumerable.Range(0, 31).Select(i =>
                new JObject { { "text", "x" }, { "isCheckbox", false }, { "done", false } }));
            DocumentRead<NoteList> read = HudDocuments.ReadNotes("notes/to-do", With(NotesExample, "lines", lines));
            AssertRejected(read, RejectCodes.Limit);
            Assert.AreEqual("lines: more than 30", read.Message);

            string secret = new string('z', 81);
            read = HudDocuments.ReadNotes("notes/to-do", Parse(NotesExample.Replace("Top task first", secret)));
            AssertRejected(read, RejectCodes.Limit);
            StringAssert.DoesNotContain("zz", read.Message);

            AssertRejected(HudDocuments.ReadNotes("notes/to-do",
                With(NotesExample, "extra", new string('a', 70000))), RejectCodes.TooLarge);
        }

        [Test]
        public void IdsAreChecked()
        {
            AssertRejected(HudDocuments.ReadNotes("notes/bench", Parse(NotesExample)), RejectCodes.IdMismatch);
            AssertRejected(HudDocuments.ReadNotes("chat/1", Parse(NotesExample)), RejectCodes.UnknownKind);
            AssertRejected(HudDocuments.ReadProfile("profile/desk", Parse(ProfileExample), null, new[] { "Desk" }),
                RejectCodes.Conflict);
            Assert.AreEqual(RejectCodes.Invalid, HudDocuments.CheckDelete("timer"));
            Assert.AreEqual(RejectCodes.UnknownKind, HudDocuments.CheckDelete("chat/1"));
            Assert.IsNull(HudDocuments.CheckDelete("scan/a1"));
        }

        [Test]
        public void SomeDeletesAreRefused()
        {
            HudContent content = Content();
            Assert.IsTrue(HudDocuments.RefusesDelete("profile/desk", content, Shipped()));
            Assert.IsFalse(HudDocuments.RefusesDelete("notes/bench", content, Shipped()));
            content.State.Notes.RemoveById("to-do");
            Assert.IsTrue(HudDocuments.RefusesDelete("notes/bench", content, Shipped()));
        }

        // ---- Hashes, ids, defaults

        [Test]
        public void TheHashSurvivesARoundTripAndSeesChanges()
        {
            Profile p = Desk("1");
            string hash = HudDocuments.Hash(HudDocuments.Write(p));
            Profile back = Value(HudDocuments.ReadProfile("profile/desk", HudDocuments.Write(p), p, null));
            Assert.AreEqual(hash, HudDocuments.Hash(HudDocuments.Write(back)));

            p.Groups[0].Widgets[0].Options["page"] = "3";
            Assert.AreEqual(hash, HudDocuments.Hash(HudDocuments.Write(p)), "turning a page is not an edit");
            p.ThemeId = "aegis";
            Assert.AreNotEqual(hash, HudDocuments.Hash(HudDocuments.Write(p)));
        }

        [Test]
        public void TheHashIgnoresPropertyOrderAndThePicture()
        {
            Assert.AreEqual(HudDocuments.Hash(Parse(@"{""a"":1,""b"":{""c"":2,""d"":3}}")),
                HudDocuments.Hash(Parse(@"{""b"":{""d"":3,""c"":2},""a"":1}")));

            ScanEntry entry = Value(HudDocuments.ReadScan("scan/" + ScanId, Parse(ScanExample), null)).Entry;
            var picture = ScanPictureInfo.Of(new byte[] { 0xFF, 0xD8, 0xFF });
            Assert.AreEqual(3, picture.Bytes);
            Assert.AreEqual(HudDocuments.Hash(HudDocuments.Write(entry, null)),
                HudDocuments.Hash(HudDocuments.Write(entry, picture)));
        }

        [Test]
        public void AFreshStateIsDefaultContent()
        {
            HudContent content = Content();
            ShippedProfiles shipped = Shipped();
            List<string> ids = HudDocuments.Enumerate(content, shipped, null);
            CollectionAssert.AreEqual(new[] { "notes/bench", "notes/to-do", "timer", "weather", "prefs" }, ids);
            foreach (string id in ids)
                Assert.IsTrue(HudDocuments.IsDefault(id, HudDocuments.Write(id, content, 0), shipped), id);

            content.State.Notes.AddLine("Bench", "Order flux", true);
            content.State.Use24Hour = false;
            foreach (string id in new[] { "notes/bench", "prefs" })
                Assert.IsFalse(HudDocuments.IsDefault(id, HudDocuments.Write(id, content, 0), shipped), id);
        }

        [Test]
        public void AShippedProfileIsADocumentOnlyOnceEdited()
        {
            HudContent content = Content();
            ShippedProfiles shipped = Shipped();
            content.Profiles = new List<Profile> { Desk("4") };
            CollectionAssert.DoesNotContain(HudDocuments.Enumerate(content, shipped, null), "profile/desk");

            var index = new SyncIndex();
            index.Accept("profile/desk", new Revision(5, "pc_ffeeddccbbaa9988"), false, "");
            CollectionAssert.Contains(HudDocuments.Enumerate(content, shipped, index), "profile/desk");

            content.Profiles[0].Name = "Mine";
            CollectionAssert.Contains(HudDocuments.Enumerate(content, shipped, null), "profile/desk");
            Assert.IsFalse(shipped.Matches(content.Profiles[0]));
        }

        [Test]
        public void DocumentsAreAppliedByKindUpsertsFirst()
        {
            var documents = new[]
            {
                new LinkDocument { Id = "prefs" },
                new LinkDocument { Id = "profile/old", Deleted = true },
                new LinkDocument { Id = "scan/a1" },
                new LinkDocument { Id = "profile/new" }
            };
            CollectionAssert.AreEqual(new[] { "profile/new", "profile/old", "prefs", "scan/a1" },
                HudDocuments.InApplyOrder(documents).Select(d => d.Id));
        }

        [Test]
        public void ARenamedListIsNoticed()
        {
            HudContent content = Content();
            var incoming = new NoteList { Id = "shop", Name = "bench" };
            NoteList applied = content.State.Notes.Apply(incoming.Id, incoming.Name, incoming.Lines);
            Assert.IsTrue(HudDocuments.WasRenamed(incoming, applied));
            Assert.IsFalse(HudDocuments.WasRenamed(applied, applied));
        }
    }
}
