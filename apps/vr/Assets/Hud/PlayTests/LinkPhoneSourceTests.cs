using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The phone source over a link service of the test's own, with the phone played by the test.
    /// Nothing connects, and the readings are made up.
    /// </summary>
    public sealed class LinkPhoneSourceTests
    {
        const string Data = "{\"type\":\"sensors.data\",\"v\":1,\"atMs\":5,\"battery\":{\"percent\":80}}";
        const string OutOfRange = "{\"type\":\"sensors.data\",\"v\":1,\"atMs\":6,\"location\":{\"lat\":91,\"lon\":0}}";
        const string UnknownVersion = "{\"type\":\"sensors.data\",\"v\":2,\"atMs\":7,\"battery\":{\"percent\":1}}";
        const string Align = "{\"type\":\"sensors.align\",\"atMs\":8}";
        const string BadAlign = "{\"type\":\"sensors.align\",\"atMs\":-1}";

        HudApp app;
        LinkService link;
        LinkPhoneSource source;
        MemoryLinkFiles files;
        FakeServer phone;
        int aligns;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return LinkTestRun.LoadScene();
            app = HudApp.Instance;
            phone = FakeServer.Phone();
            files = new MemoryLinkFiles { PhonePairing = phone.Record() };
            source = new LinkPhoneSource(() => link != null ? link.Phone : null);
            aligns = 0;
        }

        [TearDown]
        public void TearDown()
        {
            source?.Dispose();
            if (link != null) link.Dispose();
            link = null;
        }

        void Open()
        {
            link = new LinkService(app, app.Services,
                new LinkParts { Files = files, CreateTransport = _ => new Switchboard(phone) });
        }

        /// <summary>Counts the aligns read off the link, which shows that what was said before them was too.</summary>
        void CountAligns() { link.Phone.AlignRequested += _ => aligns++; }

        IEnumerator Until(System.Func<bool> done, string what) { return LinkTestRun.Until(link, done, what); }

        IEnumerator Connected()
        {
            return Until(() => source.State == PhoneLinkState.Connected, "the link");
        }

        List<PhoneMessage> Drain()
        {
            var all = new List<PhoneMessage>();
            PhoneMessage next;
            while (source.TryReceive(out next)) all.Add(next);
            return all;
        }

        SensorsSubMessage LastSub() { return phone.Got.OfType<SensorsSubMessage>().Last(); }

        static PhoneWants Wants(string widget) { return PhoneWants.For(new[] { widget }, true, true); }

        [UnityTest]
        public IEnumerator NothingIsSentBeforeThereIsALink()
        {
            PhoneMessage next;
            Assert.AreEqual(PhoneLinkState.NotPaired, source.State);
            Assert.IsFalse(source.Subscribe(Wants("motion")));
            Assert.IsFalse(source.TryReceive(out next));

            Open();
            Assert.AreEqual(PhoneLinkState.Offline, source.State);
            Assert.IsFalse(source.Subscribe(Wants("motion")));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SubscribingSendsGroupsAndRate()
        {
            Open();
            yield return Connected();
            Assert.AreEqual(1, source.Session);

            Assert.IsTrue(source.Subscribe(Wants("motion")));
            CollectionAssert.AreEqual(new[] { PhoneGroups.Location, PhoneGroups.Steps }, LastSub().Groups);
            Assert.AreEqual("live", LastSub().LocationRate);

            Assert.IsTrue(source.Subscribe(Wants("weather")));
            CollectionAssert.AreEqual(new[] { PhoneGroups.Location }, LastSub().Groups);
            Assert.AreEqual("slow", LastSub().LocationRate);

            Assert.IsTrue(source.Subscribe(Wants("phone")));
            Assert.IsNull(LastSub().LocationRate);
        }

        [UnityTest]
        public IEnumerator ALinkAlreadyUpCountsAsConnected()
        {
            Open();
            yield return Until(() => link.Phone.LastSyncUtcMs > 0, "the first sync");
            Assert.AreEqual(PhoneLinkState.Connected, source.State);
            Assert.AreEqual(1, source.Session);
            Assert.IsTrue(source.Subscribe(Wants("phone")));
        }

        [UnityTest]
        public IEnumerator OnlyUsableMessagesComeOutInOrder()
        {
            Open();
            yield return Connected();
            CountAligns();
            Assert.IsTrue(source.Subscribe(Wants("phone")));

            phone.Say(Data);
            phone.Say(OutOfRange);
            phone.Say(UnknownVersion);
            phone.Say(BadAlign);
            phone.Say(Align);
            yield return Until(() => aligns == 2, "both aligns");

            List<PhoneMessage> got = Drain();
            Assert.AreEqual(2, got.Count);
            Assert.AreEqual(80, got[0].Data.Battery.Percent);
            Assert.IsFalse(got[0].Align);
            Assert.IsNull(got[1].Data);
            Assert.IsTrue(got[1].Align);
            Assert.AreEqual(PhoneLinkState.Connected, source.State);
            Assert.AreEqual(LinkStatus.Connected, link.Phone.State);
        }

        [UnityTest]
        public IEnumerator TheOldestAreDroppedFromAFullQueue()
        {
            Open();
            yield return Connected();
            CountAligns();
            Assert.IsTrue(source.Subscribe(Wants("phone")));

            for (int i = 1; i <= 20; i++) phone.Say("{\"type\":\"sensors.data\",\"v\":1,\"atMs\":" + i + "}");
            phone.Say(Align);
            yield return Until(() => aligns == 1, "the align");

            List<PhoneMessage> got = Drain();
            Assert.AreEqual(16, got.Count);
            Assert.AreEqual(6, got[0].Data.AtMs);
            Assert.IsTrue(got[15].Align);
        }

        [UnityTest]
        public IEnumerator AReconnectIsANewSessionWithAnEmptyQueue()
        {
            Open();
            yield return Connected();
            CountAligns();
            int first = source.Session;
            phone.Say(Align);
            yield return Until(() => aligns == 1, "the align");

            phone.Break();
            yield return Until(() => source.State == PhoneLinkState.Offline, "the loss of the link");
            Assert.IsEmpty(Drain());
            Assert.IsFalse(source.Subscribe(Wants("phone")));

            yield return Connected();
            Assert.AreEqual(first + 1, source.Session);
            Assert.IsTrue(source.Subscribe(Wants("phone")));
        }

        [UnityTest]
        public IEnumerator ForgettingThePhoneUnpairsTheSource()
        {
            Open();
            yield return Connected();
            link.Phone.Forget();
            Assert.AreEqual(PhoneLinkState.NotPaired, source.State);
            Assert.IsFalse(source.Subscribe(Wants("phone")));
        }
    }
}
