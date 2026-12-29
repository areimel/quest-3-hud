using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    public class DescriberApiTests
    {
        private const string Description =
            "{\"name\":\"Mug\",\"category\":\"Kitchenware\",\"summary\":\"A ceramic mug.\","
            + "\"details\":[\"Ceramic\",\"Holds hot drinks\"]}";

        private static string Reply(JToken content, string finish = "stop")
        {
            return new JObject
            {
                ["choices"] = new JArray
                {
                    new JObject
                    {
                        ["finish_reason"] = finish,
                        ["message"] = new JObject { ["role"] = "assistant", ["content"] = content }
                    }
                }
            }.ToString();
        }

        private static ScanDescription Parse(string body)
        {
            ScanDescription description;
            string error;
            Assert.IsTrue(DescriberApi.TryParseResponse(body, out description, out error), error);
            Assert.IsNull(error);
            return description;
        }

        private static string Error(string body)
        {
            ScanDescription description;
            string error;
            Assert.IsFalse(DescriberApi.TryParseResponse(body, out description, out error));
            Assert.IsNull(description);
            Assert.IsNotEmpty(error);
            return error;
        }

        [TestCase("192.168.1.20:8888", "http://192.168.1.20:8888")]
        [TestCase("  192.168.1.20:8888/  ", "http://192.168.1.20:8888")]
        [TestCase("http://10.0.0.2:8888", "http://10.0.0.2:8888")]
        [TestCase("https://host", "https://host")]
        [TestCase("https://host/", "https://host")]
        [TestCase("10.0.0.2:8888/v1", "http://10.0.0.2:8888")]
        [TestCase("10.0.0.2:8888/v1/", "http://10.0.0.2:8888")]
        [TestCase("http://10.0.0.2:8888/v1/chat/completions", "http://10.0.0.2:8888")]
        [TestCase("https://host/proxy/v1", "https://host/proxy")]
        [TestCase("localhost", "http://localhost")]
        public void AddressesNormaliseToTheSameEndpoints(string typed, string root)
        {
            Assert.AreEqual(root + "/v1/chat/completions", DescriberApi.Endpoint(typed));
            Assert.AreEqual(root + "/v1/models", DescriberApi.ModelsUrl(typed));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("http://")]
        [TestCase("ftp://host")]
        [TestCase("my server")]
        [TestCase("host:port")]
        [TestCase("http://host?key=1")]
        [TestCase("http://user:pass@host")]
        public void UnusableAddressesGiveNull(string typed)
        {
            Assert.IsNull(DescriberApi.Endpoint(typed));
            Assert.IsNull(DescriberApi.ModelsUrl(typed));
        }

        [Test]
        public void SettingsNormaliseAndReportWhetherTheyCanBeUsed()
        {
            var settings = new ScanSettings { ServerUrl = null, Model = "  " };
            settings.Normalise();
            Assert.AreEqual("", settings.ServerUrl);
            Assert.AreEqual("default", settings.Model);

            settings.ServerEnabled = true;
            Assert.IsFalse(settings.IsConfigured);
            settings.ServerUrl = " 10.0.0.2:8888 ";
            settings.Normalise();
            Assert.AreEqual("10.0.0.2:8888", settings.ServerUrl);
            Assert.IsTrue(settings.IsConfigured);
            settings.ServerEnabled = false;
            Assert.IsFalse(settings.IsConfigured);
        }

        [Test]
        public void RequestCarriesImageHintAndSchema()
        {
            var body = JObject.Parse(DescriberApi.BuildRequest("vision", "QUJD", "cup"));

            Assert.AreEqual("vision", (string)body["model"]);
            Assert.AreEqual(400, (int)body["max_tokens"]);
            Assert.IsFalse((bool)body["stream"]);
            Assert.Less((double)body["temperature"], 0.5);
            Assert.AreEqual("system", (string)body["messages"][0]["role"]);
            Assert.AreEqual("user", (string)body["messages"][1]["role"]);

            var parts = (JArray)body["messages"][1]["content"];
            Assert.AreEqual("image_url", (string)parts[0]["type"]);
            Assert.AreEqual("data:image/jpeg;base64,QUJD", (string)parts[0]["image_url"]["url"]);
            Assert.AreEqual("text", (string)parts[1]["type"]);
            StringAssert.Contains("\"cup\"", (string)parts[1]["text"]);

            var format = body["response_format"];
            Assert.AreEqual("json_schema", (string)format["type"]);
            Assert.AreEqual("scan_description", (string)format["json_schema"]["name"]);
            Assert.IsTrue((bool)format["json_schema"]["strict"]);
            var schema = format["json_schema"]["schema"];
            Assert.IsFalse((bool)schema["additionalProperties"]);
            Assert.AreEqual(4, ((JArray)schema["required"]).Count);
            Assert.AreEqual("array", (string)schema["properties"]["details"]["type"]);
            Assert.AreEqual("string", (string)schema["properties"]["details"]["items"]["type"]);
        }

        [Test]
        public void ReadsAPlainReply()
        {
            var description = Parse(Reply(Description));
            Assert.AreEqual("Mug", description.Name);
            Assert.AreEqual("Kitchenware", description.Category);
            Assert.AreEqual("A ceramic mug.", description.Summary);
            CollectionAssert.AreEqual(new[] { "Ceramic", "Holds hot drinks" }, description.Details);
        }

        [Test]
        public void ReadsFencedAndChattyReplies()
        {
            Assert.AreEqual("Mug", Parse(Reply("```json\n" + Description + "\n```")).Name);
            Assert.AreEqual("Mug", Parse(Reply("<think>{maybe}</think>Here it is: " + Description + " Done.")).Name);
        }

        [Test]
        public void ReadsContentGivenAsParts()
        {
            var parts = new JArray { new JObject { ["type"] = "text", ["text"] = Description } };
            Assert.AreEqual("Mug", Parse(Reply(parts)).Name);
        }

        [Test]
        public void KeysIgnoreCaseAndDetailsMayBeAStringOrMissing()
        {
            var one = Parse(Reply("{\"Name\":\"Mug\",\"DETAILS\":\"Ceramic\"}"));
            Assert.AreEqual("Mug", one.Name);
            CollectionAssert.AreEqual(new[] { "Ceramic" }, one.Details);
            CollectionAssert.IsEmpty(Parse(Reply("{\"name\":\"Mug\"}")).Details);
        }

        [TestCase("{\"error\":{\"message\":\"Invalid API key\"}}", "Invalid API key")]
        [TestCase("{\"error\":\"No model loaded\"}", "No model loaded")]
        [TestCase("{\"detail\":\"Not authenticated\"}", "Not authenticated")]
        [TestCase("{\"detail\":[{\"msg\":\"Field required\"}]}", "Field required")]
        [TestCase("{\"error\":{}}", "Server error")]
        public void ErrorBodiesGiveTheirReason(string body, string expected)
        {
            Assert.AreEqual(expected, Error(body));
            string reason;
            Assert.IsTrue(DescriberApi.TryParseError(body, out reason));
            Assert.AreEqual(expected, reason);
        }

        [Test]
        public void LongReasonsAreShortened()
        {
            var reason = Error("{\"error\":\"" + new string('x', 500) + "\"}");
            Assert.LessOrEqual(reason.Length, 100);
            StringAssert.EndsWith("...", reason);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("<html>502 Bad Gateway</html>")]
        [TestCase("[1,2]")]
        [TestCase("{}")]
        [TestCase("{\"choices\":[]}")]
        [TestCase("{\"choices\":[{\"message\":{\"content\":null}}]}")]
        [TestCase("{\"choices\":[{\"message\":{\"content\":\"I cannot tell.\"}}]}")]
        [TestCase("{\"choices\":[{\"message\":{\"content\":\"{broken}\"}}]}")]
        [TestCase("{\"choices\":[{\"message\":{\"content\":\"{}\"}}]}")]
        public void GarbageFailsWithAReason(string body)
        {
            Error(body);
            string reason;
            Assert.IsFalse(DescriberApi.TryParseError(body, out reason));
        }

        [Test]
        public void ATruncatedReplySaysSo()
        {
            Assert.AreEqual("Reply was cut off", Error(Reply("{\"name\":\"Mu", "length")));
        }
    }
}
