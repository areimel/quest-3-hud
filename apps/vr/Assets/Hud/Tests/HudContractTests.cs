using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Application = UnityEngine.Application;

namespace Hud.Tests
{
    /// <summary>
    /// Checks the C# code against packages/schema/hud-contract.json, which the TypeScript side also
    /// checks. Each test covers one block of the contract.
    /// </summary>
    public class HudContractTests
    {
        private const float Tol = 0.001f;

        private static JObject Contract()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "packages", "schema", "hud-contract.json"));
            return JObject.Parse(File.ReadAllText(path));
        }

        private static string[] Strings(JToken array) { return ((JArray)array).Select(x => (string)x).ToArray(); }

        private static string[] JsonFiles(string folder)
        {
            string dir = Path.Combine(Application.dataPath, "Hud", "Resources", "hud", folder);
            return Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => File.ReadAllText(f)).ToArray();
        }

        private static SlotSize Form(string name) { return (SlotSize)Enum.Parse(typeof(SlotSize), name); }

        private static void AssertNear(float expected, float actual, string what)
        {
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), what);
        }

        private static void AssertValues(JToken node, params (string Key, object Actual)[] values)
        {
            foreach (var v in values) Assert.AreEqual(v.Actual, node[v.Key].ToObject(v.Actual.GetType()), v.Key);
        }

        /// <summary>Compares each named contract number with the C# value, within <see cref="Tol"/>.</summary>
        private static void AssertNears(JToken node, params (string Key, float Actual)[] values)
        {
            foreach (var v in values) AssertNear(node[v.Key].ToObject<float>(), v.Actual, v.Key);
        }

        private static void AssertSize(JToken size, UnityEngine.Vector2? actual, string what)
        {
            Assert.IsTrue(actual.HasValue, what + " has no minimum size");
            AssertNear((float)size["width"], actual.Value.x, what + " width");
            AssertNear((float)size["height"], actual.Value.y, what + " height");
        }

        private static void AssertEnum<T>(JObject enums, string key) where T : struct
        {
            Assert.That(Enum.GetNames(typeof(T)), Is.EqualTo(Strings(enums[key])), key);
        }

        [Test]
        public void Widgets_IdsNamesFormsAndMinSizesMatch()
        {
            JArray widgets = (JArray)Contract()["widgets"];
            Assert.That(WidgetRegistry.All.Select(d => d.Id).ToArray(),
                Is.EquivalentTo(widgets.Select(w => (string)w["id"]).ToArray()));
            string fallback = (string)Contract()["widgetFit"]["edgeFallsBackTo"];
            foreach (JToken w in widgets)
            {
                WidgetDefinition def = WidgetRegistry.Find((string)w["id"]);
                Assert.IsNotNull(def, (string)w["id"]);
                Assert.AreEqual((string)w["name"], def.Name, def.Id + " name");
                string[] forms = Strings(w["forms"]);
                SlotSize sizes = SlotSize.None;
                foreach (string f in forms) sizes |= Form(f);
                Assert.AreEqual(sizes, def.Sizes, def.Id + " forms");
                foreach (string f in forms) AssertSize(w["minSizes"][f], def.MinSize(Form(f)), def.Id + " " + f);

                // widgetFit: an Edge uses its Edge layout, else the fallback form, else cannot go there.
                string used = forms.Contains("Edge") ? "Edge" : forms.Contains(fallback) ? fallback : null;
                if (used == null) Assert.IsNull(def.MinSize(SlotSize.Edge), def.Id + " cannot go in an Edge");
                else AssertSize(w["minSizes"][used], def.MinSize(SlotSize.Edge), def.Id + " in an Edge");
            }
        }

        [Test]
        public void Widgets_OptionsInTheHeadsetMenuMatchContract()
        {
            int compared = 0;
            foreach (WidgetDefinition def in WidgetRegistry.All)
            {
                var options = (JObject)Contract()["widgets"].First(w => (string)w["id"] == def.Id)["options"];
                // Notes and timers have options of their own, set in the widget and not in the menu.
                if (def.Options.Count > 0)
                    Assert.That(def.Options.Select(o => o.Key), Is.EqualTo(options.Properties().Select(p => p.Name)), def.Id);
                foreach (WidgetOption option in def.Options)
                {
                    string name = def.Id + "." + option.Key;
                    var expected = (JObject)options[option.Key];
                    Assert.AreEqual((string)expected["name"], option.Name, name + " name");
                    Assert.AreEqual((string)expected["type"], option.Multiple ? "enumList" : "enum", name);
                    Assert.AreEqual((string)expected["default"], option.Default ?? "", name + " default");
                    string[] values = Strings(expected["values"]);
                    Assert.That(option.Values, Is.EqualTo(values), name + " values");
                    if (expected["labels"] != null)
                        Assert.That(option.Labels, Is.EqualTo(values.Select(v => (string)expected["labels"][v])), name + " labels");
                    compared++;
                }
            }
            Assert.Greater(compared, 0);
        }

        [Test]
        public void Layout_SectionsConstantsAndReasonsMatchContract()
        {
            JObject layout = (JObject)Contract()["layout"];
            float units = (float)layout["unitsPerDegree"];
            float centre = (float)layout["centreLinePitchDegrees"];
            var sections = (JArray)layout["sections"];
            Assert.AreEqual(sections.Count, SectionLayout.All.Count, "section count");
            foreach (JToken s in sections)
            {
                SectionId id;
                Assert.IsTrue(Enum.TryParse((string)s["id"], out id), (string)s["id"]);
                SectionSpec spec = SectionLayout.Get(id);
                Assert.AreEqual((string)s["form"], spec.Form.ToString(), id + " form");
                Assert.AreEqual((string)s["flow"], spec.Flow.ToString(), id + " flow");
                Assert.AreEqual((string)s["anchor"], spec.Anchor.ToString(), id + " anchor");
                Assert.AreEqual((bool)s["overlayOnly"], spec.OverlayOnly, id + " overlayOnly");
                AssertNear((float)s["yaw"] * units, spec.Rect.X, id + " x");
                AssertNear(((float)s["pitch"] - centre) * units, spec.Rect.Y, id + " y");
                AssertNear((float)s["width"] * units, spec.Rect.Width, id + " width");
                AssertNear((float)s["height"] * units, spec.Rect.Height, id + " height");
            }
            AssertNears(layout, ("unitsPerDegree", VisorSurface.UnitsPerDegree),
                ("centreLinePitchDegrees", VisorSurface.CentreLinePitchDegrees),
                ("unitsPerMetre", VisorSurface.UnitsPerMetre), ("flowGap", SectionFlow.Gap));
            var reasons = new Dictionary<string, string>
            {
                { "NoRoom", ProfileEditor.NoRoom }, { "CannotGoThere", ProfileEditor.CannotGoThere }, { "KeptClear", ProfileEditor.KeptClear },
                { "NoSuchGroup", ProfileEditor.NoSuchGroup }, { "NoSuchWidget", ProfileEditor.NoSuchWidget },
                { "AlreadyThere", ProfileEditor.AlreadyThere }, { "CannotMoveFurther", ProfileEditor.CannotMoveFurther },
            };
            var contract = (JObject)Contract()["layout"]["editorReasons"];
            Assert.AreEqual(contract.Properties().Count(), reasons.Count, "reason count");
            foreach (var r in reasons) Assert.AreEqual((string)contract[r.Key], r.Value, r.Key);
            AssertNears(layout["comfort"], ("maxYawDegrees", SectionLayout.MaxYawDegrees),
                ("minPitchDegrees", SectionLayout.MinPitchDegrees), ("maxPitchDegrees", SectionLayout.MaxPitchDegrees));
        }

        [Test]
        public void Layout_VerticalStacksGoUpwardOnlyWhereContractSays()
        {
            string[] upward = Strings(Contract()["layout"]["upwardSections"]);
            foreach (SectionSpec spec in SectionLayout.All)
            {
                if (spec.Flow != FlowAxis.Vertical) continue;
                var two = new[] { new FlatRect(0f, 0f, spec.Rect.Width, 1f), new FlatRect(0f, 0f, spec.Rect.Width, 1f) };
                FlatRect[] rects = SectionFlow.Arrange(spec, two);
                Assert.IsNotNull(rects, spec.Id + " two items fit");
                Assert.AreEqual(upward.Contains(spec.Id.ToString()), rects[0].Y < rects[1].Y, spec.Id + " direction");
            }
        }

        [Test]
        public void Limits_NotesMatch()
        {
            JToken notes = Contract()["limits"]["notes"];
            AssertValues(notes, ("maxLinesPerList", NotesBook.MaxLinesPerList), ("maxLineLength", NotesBook.MaxLineLength));
            var book = new NotesBook();
            book.AddList(new string('x', 40));
            Assert.AreEqual((int)notes["maxNameLength"], book.Lists[0].Name.Length, "list name length");
            Assert.AreEqual((string)notes["fallbackListName"], new NotesBook().GetOrCreate("   ").Name, "fallback name");
        }

        [Test]
        public void Limits_ScanAndTimerMatch()
        {
            JObject limits = (JObject)Contract()["limits"];
            AssertValues(limits["scanDescription"],
                ("maxNameLength", ScanDescription.MaxNameLength), ("maxCategoryLength", ScanDescription.MaxCategoryLength),
                ("maxSummaryLength", ScanDescription.MaxSummaryLength), ("maxDetails", ScanDescription.MaxDetails),
                ("maxDetailLength", ScanDescription.MaxDetailLength));
            AssertValues(limits["scanCatalog"], ("version", ScanCatalog.CurrentVersion), ("maxEntries", ScanCatalog.MaxEntries));
            AssertValues(Contract()["addedByLink"], ("scanNotesMaxLength", ScanEntry.MaxNotesLength),
                ("scanMaxTags", ScanEntry.MaxTags), ("scanTagMaxLength", ScanEntry.MaxTagLength));
            JToken timer = Contract()["limits"]["timer"];
            Assert.That(TimerEngine.PresetsMs, Is.EqualTo(((JArray)timer["presetsMs"]).Select(x => (long)x).ToArray()), "presets");
            var state = new TimerState();
            TimerEngine.SetCountdown(state, 0, 0);
            AssertValues(timer, ("minLengthMs", state.DurationMs), ("urgentMs", TimerView.UrgentMs),
                ("overdueAfterMs", TimerView.OverdueAfterMs));
        }

        [Test]
        public void Limits_FollowAndPrefsMatch()
        {
            JObject follow = (JObject)Contract()["limits"]["follow"];
            AssertFollow(follow, "deadZoneDegrees", s => s.DeadZoneDegrees, (s, v) => s.DeadZoneDegrees = v);
            AssertFollow(follow, "pitchDeadZoneDegrees", s => s.PitchDeadZoneDegrees, (s, v) => s.PitchDeadZoneDegrees = v);
            AssertFollow(follow, "easeSeconds", s => s.EaseSeconds, (s, v) => s.EaseSeconds = v);
            AssertFollow(follow, "distance", s => s.Distance, (s, v) => s.Distance = v);
            AssertFollow(follow, "scale", s => s.Scale, (s, v) => s.Scale = v);
            AssertFollow(follow, "swayStrength", s => s.SwayStrength, (s, v) => s.SwayStrength = v);

            JObject prefs = (JObject)Contract()["limits"]["prefs"];
            var state = new AppState();
            state.Brightness = -5f;
            state.Normalise();
            AssertNear((float)prefs["brightness"]["min"], state.Brightness, "brightness min");
            state.Brightness = 5f;
            state.Normalise();
            AssertNear((float)prefs["brightness"]["max"], state.Brightness, "brightness max");
            AssertNears(prefs["curveRadius"], ("min", VisorSettings.MinCurveRadius), ("max", VisorSettings.MaxCurveRadius),
                ("default", VisorSettings.DefaultCurveRadius));
        }

        private static void AssertFollow(JObject follow, string key, Func<FollowSettings, float> get, Action<FollowSettings, float> set)
        {
            JToken limit = follow[key];
            var s = new FollowSettings();
            AssertNear((float)limit["default"], get(s), key + " default");
            set(s, -1000f); s.Clamp();
            AssertNear((float)limit["min"], get(s), key + " min");
            set(s, 1000f); s.Clamp();
            AssertNear((float)limit["max"], get(s), key + " max");
        }

        [Test]
        public void Limits_ProfileIdMatchesPatternAndStemLength()
        {
            JToken profile = Contract()["limits"]["profile"];
            Assert.AreEqual((int)profile["version"], Profile.CurrentVersion);
            var pattern = new Regex((string)profile["idPattern"]);
            string[] samples = { "a", "A_b-9", new string('a', 64), new string('a', 65), "a b", "", "\u00e9", "a/b", "x.y" };
            foreach (string id in samples)
                Assert.AreEqual(pattern.IsMatch(id), ProfileStore.IsSafeId(id), "id '" + id + "'");
            var store = new ProfileStore(new string[0], null);
            Profile copy = store.Duplicate("default", new string('q', 50));
            Assert.AreEqual((int)profile["idStemMaxLength"], copy.Id.Length, "id stem length");
        }

        [Test]
        public void Enums_NamesAndFlagValuesMatchContract()
        {
            JObject enums = (JObject)Contract()["enums"];
            AssertEnum<TimerMode>(enums, "TimerMode"); AssertEnum<PomodoroPhase>(enums, "PomodoroPhase");
            AssertEnum<TimerEventKind>(enums, "TimerEventKind"); AssertEnum<TemperatureUnit>(enums, "TemperatureUnit");
            AssertEnum<FollowMode>(enums, "FollowMode"); AssertEnum<SectionId>(enums, "SectionId");
            AssertEnum<FlowAxis>(enums, "FlowAxis"); AssertEnum<SectionAnchor>(enums, "SectionAnchor");
            AssertEnum<DescribeStatus>(enums, "DescribeStatus");
            AssertEnum<EffectLevel>(enums, "EffectLevel");
            Assert.AreEqual(10, enums.Properties().Count(), "every contract enum is checked");

            JObject flags = (JObject)Contract()["flagEnums"]["SlotSize"];
            Assert.That(Enum.GetNames(typeof(SlotSize)), Is.EqualTo(flags.Properties().Select(p => p.Name).ToArray()));
            foreach (JProperty p in flags.Properties()) Assert.AreEqual((int)p.Value, (int)Form(p.Name), p.Name);
        }

        [Test]
        public void Themes_OrderNamesAndDefaultMatch()
        {
            JObject themes = (JObject)Contract()["themes"];
            var store = new ThemeStore(JsonFiles("themes"));
            string[] order = Strings(themes["order"]);
            Assert.That(store.Ids.ToArray(), Is.EqualTo(order), "theme order");
            foreach (string id in order) Assert.AreEqual((string)themes["names"][id], store.Get(id).Name, id + " name");
            Assert.AreEqual((string)themes["default"], store.Get(null).Id, "default theme");
        }

        [Test]
        public void ShippedProfiles_OrderAndDefaultMatch()
        {
            JObject shipped = (JObject)Contract()["shippedProfiles"];
            var store = new ProfileStore(JsonFiles("profiles"), null);
            Assert.That(store.Ids.ToArray(), Is.EqualTo(Strings(shipped["order"])), "profile order");
            Assert.AreEqual((string)shipped["default"], store.Get(null).Id, "default profile");
            Assert.IsEmpty(store.Errors);
        }

        [Test]
        public void VisorModes_OrderAndDefaultMatch()
        {
            JObject modes = (JObject)Contract()["visorModes"];
            string[] ids = VisorModeRegistry.CreateAll().Select(m => m.Id).ToArray();
            Assert.That(ids, Is.EqualTo(Strings(modes["order"])), "mode order");
            Assert.AreEqual((string)modes["default"], VisorModeIds.Standard, "default mode");
        }

        [Test]
        public void Defaults_AppStateAndTimerMatchContract()
        {
            JObject d = (JObject)Contract()["defaults"];
            var s = new AppState();
            JToken prefs = d["prefs"];
            AssertValues(prefs, ("activeProfileId", s.ActiveProfileId), ("use24Hour", s.Use24Hour),
                ("effectsEnabled", s.EffectsEnabled), ("soundEnabled", s.SoundEnabled), ("brightRoom", s.BrightRoom));
            AssertValues(prefs, ("glow", s.Glow.ToString()), ("displayTexture", s.DisplayTexture.ToString()),
                ("glass", s.Glass.ToString()), ("motes", s.Motes.ToString()));
            AssertNears(prefs, ("brightness", s.Brightness));
            AssertNears(prefs["visor"], ("curveRadius", s.Visor.CurveRadius));
            JToken weather = d["weather"];
            AssertValues(weather, ("placeName", s.Weather.PlaceName), ("hasLocation", s.Weather.HasLocation),
                ("latitude", s.Weather.Latitude), ("longitude", s.Weather.Longitude), ("unit", s.Weather.Unit.ToString()));
            AssertDefaultNotes((JArray)d["notes"], s.Notes);

            JToken t = d["timer"];
            var timer = new TimerState();
            AssertValues(t, ("mode", timer.Mode.ToString()), ("running", timer.Running), ("durationMs", timer.DurationMs),
                ("anchorUtcMs", timer.AnchorUtcMs), ("accumulatedMs", timer.AccumulatedMs), ("label", timer.Label),
                ("phase", timer.Phase.ToString()), ("workMs", timer.WorkMs), ("breakMs", timer.BreakMs),
                ("completedPomodoros", timer.CompletedPomodoros), ("alertPending", timer.AlertPending),
                ("alertDueUtcMs", timer.AlertDueUtcMs));
        }

        private static void AssertDefaultNotes(JArray lists, NotesBook book)
        {
            Assert.AreEqual(lists.Count, book.Lists.Count, "list count");
            for (int i = 0; i < lists.Count; i++)
            {
                NoteList list = book.Lists[i];
                AssertValues(lists[i], ("id", list.Id), ("name", list.Name));
                var lines = (JArray)lists[i]["lines"];
                Assert.AreEqual(lines.Count, list.Lines.Count, list.Id + " line count");
                for (int j = 0; j < lines.Count; j++)
                    AssertValues(lines[j], ("text", list.Lines[j].Text), ("isCheckbox", list.Lines[j].IsCheckbox), ("done", list.Lines[j].Done));
            }
        }

        [Test]
        public void NoteListIds_CasesMatch()
        {
            JObject ids = (JObject)Contract()["noteListIds"];
            Assert.AreEqual((int)ids["maxSlugLength"], NotesBook.SlugId(new string('a', 40)).Length, "max slug length");
            Assert.AreEqual((string)ids["fallback"], NotesBook.SlugId(""), "fallback");
            foreach (JToken c in (JArray)ids["cases"])
            {
                string name = (string)c["name"];
                string[] taken = Strings(c["taken"]);
                if (taken.Length == 0)
                {
                    Assert.AreEqual((string)c["id"], NotesBook.SlugId(name), "slug of '" + name + "'");
                    continue;
                }
                // The id rule itself: creating a list would first cut the name to the name limit.
                var held = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
                string id = LineText.Unique(NotesBook.SlugId(name), "-", int.MaxValue, held.Contains);
                Assert.AreEqual((string)c["id"], id, "id of '" + name + "'");
            }
        }

        [Test]
        public void NoteNameClash_CasesMatch()
        {
            foreach (JToken c in (JArray)Contract()["noteNameClash"]["cases"])
            {
                var book = new NotesBook();
                string[] taken = Strings(c["taken"]);
                for (int i = 0; i < taken.Length; i++) book.Lists.Add(new NoteList { Id = "held-" + i, Name = taken[i] });
                NoteList list = book.Apply("arriving", (string)c["name"], new NoteLine[0]);
                Assert.AreEqual((string)c["result"], list.Name, "name '" + c["name"] + "'");
            }
        }

        [Test]
        public void TagCases_MatchCleanNotesAndTags()
        {
            foreach (JToken c in (JArray)Contract()["tagCases"])
            {
                var entry = new ScanEntry { Tags = Strings(c["in"]).ToList() };
                entry.CleanNotesAndTags();
                Assert.That(entry.Tags, Is.EqualTo(Strings(c["out"])), "tags of " + c["in"]);
            }
        }
    }
}
