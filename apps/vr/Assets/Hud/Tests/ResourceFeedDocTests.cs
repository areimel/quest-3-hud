using System.IO;
using System.Text.RegularExpressions;
using Hud.Core;
using NUnit.Framework;
using Application = UnityEngine.Application;

namespace Hud.Tests
{
    /// <summary>Keeps the example feed in docs/resource-feed.md a valid feed for the current code.</summary>
    public class ResourceFeedDocTests
    {
        private static readonly Regex FirstJsonBlock = new Regex("```json\\s*\\n(.*?)```", RegexOptions.Singleline);

        private static string FirstExample()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "docs", "resource-feed.md"));
            Match match = FirstJsonBlock.Match(File.ReadAllText(path));
            Assert.IsTrue(match.Success, "docs/resource-feed.md has no ```json block");
            return match.Groups[1].Value;
        }

        [Test]
        public void Example_IsAValidFeedForTheCurrentVersion()
        {
            ResourceSnapshot feed;
            Assert.IsTrue(HudJson.TryRead(FirstExample(), out feed), "The example is not a feed.");
            Assert.AreEqual(ResourceSnapshot.CurrentVersion, feed.Version, "version");
        }

        [Test]
        public void Example_ListsEveryReadingInCatalogOrder()
        {
            ResourceSnapshot feed;
            Assert.IsTrue(HudJson.TryRead(FirstExample(), out feed), "The example is not a feed.");
            Assert.AreEqual(ResourceCatalog.All.Count, feed.Readings.Count, "reading count");

            for (int i = 0; i < ResourceCatalog.All.Count; i++)
            {
                ResourceDefinition definition = ResourceCatalog.All[i];
                ResourceReading reading = feed.Readings[i];
                Assert.AreEqual(definition.Id, reading.Id, "id of reading " + i);
                Assert.AreEqual(definition.Label, reading.Label, "label of " + definition.Id);
                Assert.AreEqual(definition.Unit, reading.Unit, "unit of " + definition.Id);
            }
        }
    }
}
