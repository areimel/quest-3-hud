using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class DescriberReplyTests
    {
        private const string Models = "{\"data\":[{\"id\":\"qwen\"},{\"id\":\"llava\"}]}";
        private const string ErrorBody = "{\"error\":{\"message\":\"Model is still loading\"}}";

        [Test]
        public void Read_ReturnsTheDescription()
        {
            const string body = "{\"choices\":[{\"message\":{\"content\":"
                + "\"{\\\"name\\\":\\\"Mug\\\",\\\"category\\\":\\\"Kitchen\\\",\\\"summary\\\":\\\"A cup.\\\","
                + "\\\"details\\\":[\\\"Ceramic\\\"]}\"}}]}";

            ScanDescription description;
            string error;

            Assert.IsTrue(DescriberReply.Read(200, body, out description, out error));
            Assert.AreEqual("Mug", description.Name);
            Assert.AreEqual("Kitchen", description.Category);
            Assert.AreEqual("A cup.", description.Summary);
            CollectionAssert.AreEqual(new[] { "Ceramic" }, description.Details);
            Assert.IsNull(error);
        }

        [Test]
        public void Read_FailsOnAnUnusableSuccessReply()
        {
            ScanDescription description;
            string error;

            Assert.IsFalse(DescriberReply.Read(200, "<html></html>", out description, out error));
            Assert.IsNull(description);
            Assert.IsNotEmpty(error);
        }

        [TestCase(401, ErrorBody, DescriberReply.BadKey)]
        [TestCase(403, null, DescriberReply.BadKey)]
        [TestCase(300, ErrorBody, DescriberReply.Moved)]
        [TestCase(399, null, DescriberReply.Moved)]
        [TestCase(404, ErrorBody, "Model is still loading")]
        [TestCase(500, ErrorBody, "Model is still loading")]
        [TestCase(404, "Not here", DescriberReply.NotFound)]
        [TestCase(500, "Oops", "Server error 500.")]
        [TestCase(199, null, "Server error 199.")]
        public void Failures_GiveOneSentence(long status, string body, string expected)
        {
            ScanDescription description;
            string error;
            string message;

            Assert.IsFalse(DescriberReply.Read(status, body, out description, out error));
            Assert.IsNull(description);
            Assert.AreEqual(expected, error);

            Assert.IsFalse(DescriberReply.ReadModels(status, body, "qwen", out message));
            Assert.AreEqual(expected, message);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("<html></html>")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"data\":\"qwen\"}")]
        public void ReadModels_RejectsWhatIsNotAModelList(string body)
        {
            string message;

            Assert.IsFalse(DescriberReply.ReadModels(200, body, "qwen", out message));
            Assert.AreEqual(DescriberReply.NotAModelServer, message);
        }

        [TestCase(null, true, "Connected.")]
        [TestCase("", true, "Connected.")]
        [TestCase(ScanSettings.DefaultModel, true, "Connected.")]
        [TestCase("llava", true, "Connected. Model found.")]
        [TestCase("LLaVA", false, "Connected, but that model is not listed.")]
        [TestCase("mistral", false, "Connected, but that model is not listed.")]
        public void ReadModels_LooksForTheModel(string model, bool ok, string expected)
        {
            string message;

            Assert.AreEqual(ok, DescriberReply.ReadModels(200, Models, model, out message));
            Assert.AreEqual(expected, message);
        }

        [Test]
        public void ReadModels_SkipsOddEntries()
        {
            const string body = "{\"data\":[null,3,\"qwen\",{},{\"id\":{}},{\"id\":\"qwen\"}]}";
            string message;

            Assert.IsTrue(DescriberReply.ReadModels(200, body, "qwen", out message));
        }
    }
}
