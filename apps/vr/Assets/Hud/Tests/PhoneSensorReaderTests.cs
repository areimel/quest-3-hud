using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    public class PhoneSensorReaderTests
    {
        private static JObject Load(params string[] parts)
        {
            string path = Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "packages", "schema");
            foreach (var part in parts) path = Path.Combine(path, part);
            Assert.IsTrue(File.Exists(path), "Missing file " + path);
            return JObject.Parse(File.ReadAllText(path));
        }

        private static List<JToken> Cases(string kind)
        {
            var cases = Load("vectors", "sensors.json")["data"][kind].ToList();
            Assert.IsNotEmpty(cases, kind);
            return cases;
        }

        private static JObject Message(string group, JObject fields)
        {
            var message = new JObject { ["type"] = "sensors.data", ["v"] = 1, ["atMs"] = 1000 };
            if (group != null) message[group] = fields;
            return message;
        }

        private static bool Reads(JObject message)
        {
            PhoneSnapshot snapshot;
            return PhoneSensorReader.TryRead(message, out snapshot);
        }

        [Test]
        public void Vectors_ValidMessagesAreReadAsExpected()
        {
            foreach (var testCase in Cases("valid"))
            {
                string name = (string)testCase["name"];
                PhoneSnapshot snapshot;
                Assert.IsTrue(PhoneSensorReader.TryRead((JObject)testCase["message"], out snapshot), name);
                var expected = (JObject)testCase["expected"].DeepClone();
                expected.Remove("type");
                expected.Remove("v");
                AssertSame(expected, Wire(snapshot), name);
            }
        }

        [Test]
        public void Vectors_InvalidMessagesAreRefused()
        {
            foreach (var testCase in Cases("invalid"))
            {
                PhoneSnapshot snapshot;
                Assert.IsFalse(PhoneSensorReader.TryRead((JObject)testCase["message"], out snapshot),
                    (string)testCase["name"]);
                Assert.IsNull(snapshot);
            }
        }

        [Test]
        public void NoMessage_IsRefused()
        {
            Assert.IsFalse(Reads(null));
        }

        [Test]
        public void Generation_IsIgnoredOffTheCellNetworkWhateverItHolds()
        {
            PhoneSnapshot snapshot;
            var signal = new JObject { ["network"] = "wifi", ["generation"] = 7 };

            Assert.IsTrue(PhoneSensorReader.TryRead(Message("signal", signal), out snapshot));
            Assert.IsNull(snapshot.Signal.Generation);
        }

        [Test]
        public void Contract_VersionGroupsAndStaleTimeMatch()
        {
            var protocol = Load("hud-contract.json")["protocol"];

            Assert.AreEqual((long)protocol["sensorStaleAfterMs"], PhoneMonitor.StaleAfterMs);
            Assert.AreEqual((int)protocol["sensorDataVersion"], PhoneSnapshot.CurrentVersion);
            CollectionAssert.AreEqual(protocol["sensorGroups"].Select(g => (string)g), PhoneGroups.All);
        }

        [Test]
        public void Contract_EveryLimitAndValueIsAcceptedAndJustOutsideIsNot()
        {
            var groups = (JObject)Load("hud-contract.json")["sensorFields"];
            foreach (var group in groups.Properties())
            {
                foreach (var field in ((JObject)group.Value).Properties())
                {
                    CheckField(group.Name, field.Name, (JObject)field.Value);
                }
            }
        }

        private static void CheckField(string group, string field, JObject rule)
        {
            string type = (string)rule["type"];
            string where = group + "." + field;
            if (type == "boolean") return;
            if (type == "enum")
            {
                foreach (var value in rule["values"])
                {
                    Assert.IsTrue(Reads(With(group, field, value)), where);
                }

                Assert.IsFalse(Reads(With(group, field, "other")), where);
                return;
            }

            double step = type == "integer" ? 1 : 0.001;
            foreach (var limit in new[] { "min", "max" })
            {
                if (rule[limit] == null) continue;
                double outside = (double)rule[limit] + (limit == "min" ? -step : step);
                Assert.IsTrue(Reads(With(group, field, rule[limit])), where + " " + limit);
                Assert.IsFalse(Reads(With(group, field, Number(outside, type))), where + " past " + limit);
            }
        }

        private static JToken Number(double value, string type)
        {
            return type == "integer" ? new JValue((long)value) : new JValue(value);
        }

        /// <summary>A message with one field, and whatever that field cannot go without.</summary>
        private static JObject With(string group, string field, JToken value)
        {
            var fields = new JObject();
            if (field == "lat") fields["lon"] = 0;
            if (field == "lon") fields["lat"] = 0;
            if (field == "generation") fields["network"] = "cell";
            fields[field] = value.DeepClone();
            return Message(group, fields);
        }

        private static JObject Wire(PhoneSnapshot s)
        {
            var wire = new JObject { ["atMs"] = s.AtMs };
            var l = s.Location;
            if (l != null)
            {
                wire["location"] = Fields(("lat", l.Lat), ("lon", l.Lon), ("accuracyM", l.AccuracyM),
                    ("altitudeM", l.AltitudeM), ("speedMps", l.SpeedMps), ("courseDeg", l.CourseDeg),
                    ("fixMs", l.FixMs));
            }

            var h = s.Heading;
            if (h != null)
            {
                wire["heading"] = Fields(("magneticDeg", h.MagneticDeg), ("trueDeg", h.TrueDeg),
                    ("accuracy", h.Accuracy?.ToString().ToLowerInvariant()));
            }

            if (s.Steps != null) wire["steps"] = Fields(("today", s.Steps.Today), ("sinceMs", s.Steps.SinceMs));
            if (s.Battery != null)
            {
                wire["battery"] = Fields(("percent", s.Battery.Percent), ("charging", s.Battery.Charging));
            }

            var n = s.Signal;
            if (n != null)
            {
                wire["signal"] = Fields(("network", n.Network?.ToString().ToLowerInvariant()),
                    ("generation", n.Generation), ("bars", n.Bars));
            }

            return wire;
        }

        private static JObject Fields(params (string name, object value)[] fields)
        {
            var json = new JObject();
            foreach (var field in fields)
            {
                if (field.value != null) json[field.name] = JToken.FromObject(field.value);
            }

            return json;
        }

        /// <summary>Like DeepEquals, but 0 and 0.0 are the same number.</summary>
        private static void AssertSame(JToken expected, JToken actual, string where)
        {
            var expectedObject = expected as JObject;
            if (expectedObject != null)
            {
                var actualObject = (JObject)actual;
                CollectionAssert.AreEquivalent(expectedObject.Properties().Select(p => p.Name),
                    actualObject.Properties().Select(p => p.Name), where);
                foreach (var property in expectedObject.Properties())
                {
                    AssertSame(property.Value, actualObject[property.Name], where + " " + property.Name);
                }
            }
            else if (expected.Type == JTokenType.Integer || expected.Type == JTokenType.Float)
            {
                Assert.AreEqual((double)expected, (double)actual, where);
            }
            else
            {
                Assert.IsTrue(JToken.DeepEquals(expected, actual), where);
            }
        }
    }
}
