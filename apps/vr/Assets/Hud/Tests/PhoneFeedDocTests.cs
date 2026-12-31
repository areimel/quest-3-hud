using System.IO;
using System.Text.RegularExpressions;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Application = UnityEngine.Application;

namespace Hud.Tests
{
    /// <summary>Keeps the example message in docs/phone-feed.md one the current code reads.</summary>
    public class PhoneFeedDocTests
    {
        private static readonly Regex FirstJsonBlock = new Regex("```json\\s*\\n(.*?)```", RegexOptions.Singleline);

        private static JObject FirstExample()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "docs", "phone-feed.md"));
            Match match = FirstJsonBlock.Match(File.ReadAllText(path));
            Assert.IsTrue(match.Success, "docs/phone-feed.md has no ```json block");
            return JObject.Parse(match.Groups[1].Value);
        }

        [Test]
        public void Example_IsReadByTheCurrentCode()
        {
            PhoneSnapshot reading;
            Assert.IsTrue(PhoneSensorReader.TryRead(FirstExample(), out reading), "The example is not a reading.");
        }

        [Test]
        public void Example_HoldsEveryGroup()
        {
            JObject example = FirstExample();
            foreach (string group in PhoneGroups.All) Assert.IsNotNull(example[group], group);

            PhoneSnapshot reading;
            Assert.IsTrue(PhoneSensorReader.TryRead(example, out reading));
            Assert.IsNotNull(reading.Location, "location");
            Assert.IsNotNull(reading.Heading, "heading");
            Assert.IsNotNull(reading.Steps, "steps");
            Assert.IsNotNull(reading.Battery, "battery");
            Assert.IsNotNull(reading.Signal, "signal");
        }
    }
}
