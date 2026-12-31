using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The link service in the real scene, already paired with a PC played by the test. Its files are in
    /// memory and nothing connects. Content is the developer's own, so each test takes back what it adds.
    /// </summary>
    public sealed class LinkServiceTests
    {
        const string PcId = FakeServer.PcId;
        const string TestId = "link-test";
        /// <summary>Longer than the service gathers local edits.</summary>
        const float QuietSeconds = 1f;

        HudApp app;
        LinkService link;
        FakeServer pc;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return LinkTestRun.LoadScene();
            app = HudApp.Instance;
            pc = FakeServer.Pc();
            var files = new MemoryLinkFiles { Pairing = pc.Record() };
            link = new LinkService(app, app.Services, new LinkParts { Files = files, CreateTransport = _ => pc });
        }

        [TearDown]
        public void TearDown()
        {
            if (link != null) link.Dispose();
            link = null;
        }

        IEnumerator Until(Func<bool> done, string what) { return LinkTestRun.Until(link, done, what); }

        IEnumerator Quiet()
        {
            for (float end = Time.realtimeSinceStartup + QuietSeconds; Time.realtimeSinceStartup < end;)
            {
                link.Tick(HudTime.Now);
                yield return null;
            }
        }

        IEnumerator Receive(params LinkDocument[] docs)
        {
            pc.SayDocs(docs);
            return Until(() => pc.Acknowledged, "an acknowledgement");
        }

        static Revision Rev(long later) { return new Revision(HudTime.Now.UtcMs + later, PcId); }

        static LinkDocument Doc(string id, long later, JObject body)
        {
            return new LinkDocument { Id = id, Rev = Rev(later), Body = body };
        }

        List<string> SentIds() { return pc.Got.OfType<DocsMessage>().SelectMany(m => m.Docs).Select(d => d.Id).ToList(); }

        [UnityTest]
        public IEnumerator ANoteListArrivesOnceAndGoes()
        {
            yield return Until(() => link.State == LinkStatus.Connected && link.LastSyncUtcMs > 0, "the first sync");
            Assert.AreEqual("Workshop PC", link.PcName);
            Assert.IsNull(link.Reason);
            string id = DocumentIds.Notes(TestId);
            try
            {
                var list = new NoteList { Id = TestId, Name = "Link test" };
                list.Lines.Add(new NoteLine { Text = "from the PC" });
                yield return Receive(Doc(id, 1000, HudDocuments.Write(list)));
                Assert.AreEqual("from the PC", app.State.Notes.Resolve(TestId).Lines[0].Text);
                yield return Quiet();
                CollectionAssert.DoesNotContain(SentIds(), id, "it must not come back");

                app.State.Notes.Resolve(TestId).Lines[0].Done = false;
                app.State.Notes.Resolve(TestId).Lines[0].Text = "changed here";
                app.MarkStateDirty();
                yield return Until(() => SentIds().Contains(id), "the wearer's edit");

                yield return Receive(new LinkDocument { Id = id, Rev = Rev(5000), Deleted = true });
                Assert.IsNull(app.State.Notes.Resolve(TestId));
            }
            finally
            {
                app.State.Notes.RemoveById(TestId);
                app.MarkStateDirty();
            }
        }

        [UnityTest]
        public IEnumerator TheActiveProfileIsReplacedWithOneRebuildAMessage()
        {
            yield return Until(() => link.LastSyncUtcMs > 0, "the first sync");
            string original = app.Active.Id;
            string id = DocumentIds.Profile(TestId);
            int rebuilds = 0;
            Action count = () => rebuilds++;
            app.Rebuilt += count;
            try
            {
                Profile profile = app.Active.CopyForTrial();
                profile.Id = TestId;
                profile.Name = "Link test";
                JObject prefs = HudDocuments.WritePrefs(app.State);
                prefs["activeProfileId"] = TestId;
                yield return Receive(Doc(id, 1000, HudDocuments.Write(profile)), Doc(DocumentIds.Prefs, 1000, prefs));
                Assert.AreEqual(TestId, app.Active.Id);
                Assert.AreEqual(1, rebuilds);

                profile.Name = "Renamed";
                yield return Receive(Doc(id, 2000, HudDocuments.Write(profile)));
                Assert.AreEqual("Renamed", app.Active.Name);
                Assert.AreSame(app.Profiles.Get(TestId), app.Active);
                Assert.AreEqual(2, rebuilds);

                yield return Receive(new LinkDocument { Id = id, Rev = Rev(3000), Deleted = true });
                Assert.AreNotEqual(TestId, app.Active.Id);
                CollectionAssert.DoesNotContain(app.Profiles.Ids, TestId);
                Assert.AreEqual(3, rebuilds);
                yield return Quiet();
                CollectionAssert.DoesNotContain(SentIds(), id, "nothing about the profile comes back");
            }
            finally
            {
                app.Rebuilt -= count;
                app.Profiles.Delete(TestId);
                app.SwitchProfile(original);
            }
        }

        [UnityTest]
        public IEnumerator ForgettingTellsThePcAndUnpairs()
        {
            yield return Until(() => link.State == LinkStatus.Connected, "the link");
            link.Forget();
            Assert.AreEqual(LinkStatus.Unpaired, link.State);
            Assert.IsInstanceOf<UnpairMessage>(pc.Got.Last());
            Assert.AreEqual(TransportState.Closed, pc.State);
        }

        [Test]
        public void ACodeThatCannotBeRightFailsAtOnce()
        {
            link.Pair("https://example.com/");
            Assert.AreEqual(PairStage.Failed, link.Status().Stage);
            Assert.IsNotNull(link.Status().Message);
            link.PairWithCode("example.com", 0, "7K3M-9QXT");
            Assert.AreEqual("Enter the PC's local IP address.", link.Status().Message);
            link.PairWithCode("192.168.1.20", 0, "123");
            Assert.AreEqual("The code has 8 letters and digits.", link.Status().Message);
        }
    }
}
