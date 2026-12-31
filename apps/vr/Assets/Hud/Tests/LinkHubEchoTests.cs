using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>A peer is not sent what it sent (protocol 7.4 and 12.4).</summary>
    public sealed partial class LinkHubTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void AWaitingEditThatAPeersNewerOneReplacesIsNotEchoedToThatPeer(bool fromPhone)
        {
            GoLiveBoth();
            FakeLink from = fromPhone ? phone : pc, to = fromPhone ? pc : phone;
            JObject theirs = HudDocuments.WritePrefs(content.State);
            ToggleClockStyle();
            hub.TakeEdits(Utc + now);      // queued for both, not yet sent
            LinkDocument arriving = Doc(from, "prefs", LinkNow + 1000, theirs);
            SayDocs(from, arriving);
            Run(500);

            Assert.IsEmpty(from.Docs(), "its own revision must not go back");
            Assert.AreEqual(arriving.Rev, to.Docs().Single().Rev);
        }
    }
}
