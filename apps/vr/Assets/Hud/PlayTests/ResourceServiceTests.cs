using System;
using System.Collections;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>The resource feed inside the running app, fed by a fake source.</summary>
    public sealed class ResourceServiceTests
    {
        const float SampleTimeout = 2f;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
        }

        /// <summary>The app outlives a test, and later ones should not see a fake's readings.</summary>
        [TearDown]
        public void RestoreSource()
        {
            var app = HudApp.Instance;
            if (app != null) app.Services.Get<ResourceService>().UseSource(ResourceSources.Create());
        }

        [UnityTest]
        public IEnumerator TheAppPublishesWhatTheSourceReads()
        {
            var service = HudApp.Instance.Services.Get<ResourceService>();
            Assert.IsNotNull(service);
            service.UseSource(new FakeSource { Cpu = 37f });
            var before = service.Latest;

            float giveUp = Time.realtimeSinceStartup + SampleTimeout;
            while (ReferenceEquals(service.Latest, before) && Time.realtimeSinceStartup < giveUp) yield return null;

            Assert.AreNotSame(before, service.Latest, "No sample was taken.");
            Assert.AreEqual(37f, service.Latest.Find("cpu").Value);

            ResourceSnapshot parsed;
            Assert.IsTrue(HudJson.TryRead(service.Json, out parsed));
            Assert.AreEqual(service.Latest.Version, parsed.Version);
            Assert.AreEqual(service.Latest.AtUtcMs, parsed.AtUtcMs);
            Assert.AreEqual(service.Latest.Readings.Count, parsed.Readings.Count);
            foreach (var reading in service.Latest.Readings)
            {
                var copy = parsed.Find(reading.Id);
                Assert.IsNotNull(copy, reading.Id);
                Assert.AreEqual(reading.Value, copy.Value, reading.Id);
                Assert.AreEqual(reading.Level, copy.Level, reading.Id);
            }
        }

        [UnityTest]
        public IEnumerator AFailingSourceShowsAsUnknown()
        {
            var service = HudApp.Instance.Services.Get<ResourceService>();
            service.UseSource(new FakeSource { Cpu = 37f });
            yield return null;
            yield return null;
            Assert.AreEqual(37f, service.Latest.Find("cpu").Value);

            var broken = new FakeSource { Fails = true };
            service.UseSource(broken);
            // An exception escaping the app's Update would fail the test through the log.
            yield return new WaitForSecondsRealtime(1.3f);

            Assert.Greater(broken.Reads, 0);
            Assert.IsNull(service.Latest.Find("cpu").Value, "An old number would be believed.");
            Assert.AreEqual(ResourceLevel.Unknown, service.Latest.Find("cpu").Level);
        }

        [Test]
        public void SamplesOnceASecondAndCarriesOnAfterTheClockGoesBack()
        {
            var source = new FakeSource();
            using (var service = new ResourceService(source))
            {
                var start = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
                service.Tick(new HudTime(start));
                service.Tick(new HudTime(start.AddMilliseconds(900)));
                Assert.AreEqual(1, source.Reads);
                service.Tick(new HudTime(start.AddMilliseconds(1000)));
                Assert.AreEqual(2, source.Reads);
                service.Tick(new HudTime(start.AddHours(-1)));
                Assert.AreEqual(3, source.Reads);
            }
            Assert.IsTrue(source.Disposed);
        }

        [Test]
        public void UnevenFramesLeaveNoGapsInTheHistory()
        {
            using (var service = new ResourceService(new FakeSource { Cpu = 50f }))
            {
                var start = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
                for (int frame = 0; frame < 90 * 72; frame++)
                    service.Tick(new HudTime(start.AddMilliseconds(frame * 13.9)));
                var history = service.Latest.Find("cpu").History;
                Assert.AreEqual(60, history.Count);
                Assert.IsFalse(history.Contains(null));
            }
        }

        sealed class FakeSource : IResourceSource
        {
            public float Cpu;
            public bool Fails, Disposed;
            public int Reads;

            public ResourceSample Read(long utcMs)
            {
                Reads++;
                if (Fails) throw new InvalidOperationException("Broken on purpose.");
                return new ResourceSample { CpuPercent = Cpu };
            }

            public void Dispose() { Disposed = true; }
        }
    }
}
