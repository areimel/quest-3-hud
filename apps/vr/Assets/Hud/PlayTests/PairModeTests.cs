using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using Object = UnityEngine.Object;

namespace Hud.PlayTests
{
    /// <summary>
    /// Pair mode in the real scene, with the real QR decoder, a fake camera showing a code and a fake
    /// link: nothing is written and nothing connects. Every test ends in Standard mode.
    /// </summary>
    public sealed partial class PairModeTests
    {
        const string ShotFolder = "Logs/shots";
        const string HudCode =
            "q3hud://pair?v=1&a=192.168.1.20&p=47800&i=pc_ffeeddccbbaa9988&s=AAECAwQFBgcICQoLDA0ODw&n=Test-PC";
        const string OtherCode = "https://example.com/";
        const float TimeoutSeconds = 10f;
        /// <summary>Several decode intervals.</summary>
        const float ShortWait = 1f;
        /// <summary>Longer than any theme's entrance.</summary>
        const float SettleSeconds = 1.6f;

        sealed class Fakes
        {
            public QrFeed Feed;
            public readonly List<string> Paired = new List<string>();
            public PairStatus Status = new PairStatus(PairStage.Connecting);
            public int Aborted;
            public bool BottomUp;

            public Fakes(string code)
            {
                Feed = new QrFeed(code);
            }

            public PairMode CreateMode(string previousId, PeerKind peer = PeerKind.Pc)
            {
                var decoder = new QrDecoder();
                return new PairMode(previousId, (app, idle) => new PairSources
                {
                    Feed = Feed,
                    Decode = (rgba, width, height, bottomUp) =>
                    {
                        BottomUp = bottomUp;
                        return decoder.Read(rgba, width, height, bottomUp);
                    },
                    Pair = text => Paired.Add(text),
                    Status = () => Status,
                    Abort = () => Aborted++
                }, peer);
            }
        }

        /// <summary>A camera that always sees one code, upright as the real feeds' textures are.</summary>
        sealed class QrFeed : ICameraFeed
        {
            const int Width = 640, Height = 480, CodeSide = 320;
            readonly Texture2D picture;

            public bool Running, Disposed;
            public string Trouble;

            public QrFeed(string code)
            {
                picture = Paint(code);
            }

            public bool IsReady { get { return Running && Trouble == null; } }
            public string Problem { get { return Trouble; } }
            public Texture Frame { get { return picture; } }
            public CameraView View { get { return new CameraView(70f, 55f); } }

            public void Start() { Running = true; }
            public void Stop() { Running = false; }
            public void Tick(HudTime now) { }
            public Texture2D Crop(Detection box) { return null; }

            public void Dispose()
            {
                Running = false;
                Disposed = true;
                if (picture != null) Object.Destroy(picture);
            }

            public static Texture2D Paint(string code)
            {
                BitMatrix modules = new QRCodeWriter().encode(code, BarcodeFormat.QR_CODE, 0, 0);
                int scale = CodeSide / modules.Width;
                int left = (Width - modules.Width * scale) / 2, top = (Height - modules.Height * scale) / 2;

                var pixels = new Color32[Width * Height];
                var grey = new Color32(128, 128, 128, 255);
                var white = new Color32(255, 255, 255, 255);
                var black = new Color32(0, 0, 0, 255);
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                    {
                        int u = x - left, v = y - top;
                        bool inside = u >= 0 && v >= 0 && u < modules.Width * scale && v < modules.Height * scale;
                        // Texture rows go up, so the top row of the picture is written last.
                        pixels[(Height - 1 - y) * Width + x] =
                            !inside ? grey : modules[u / scale, v / scale] ? black : white;
                    }

                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                texture.Apply(false);
                return texture;
            }
        }

        /// <summary>
        /// Like the headset's camera, it changes its picture only when no decode is running during its
        /// tick. The first picture is blank; the code is in every later one.
        /// </summary>
        sealed class LateCodeFeed : ICameraFeed
        {
            public Func<bool> Idle;
            readonly Texture2D blank = new Texture2D(640, 480, TextureFormat.RGBA32, false);
            readonly Texture2D[] code = { QrFeed.Paint(HudCode), QrFeed.Paint(HudCode) };
            Texture2D current;
            int fetched;

            public bool IsReady { get { return current != null; } }
            public string Problem { get { return null; } }
            public Texture Frame { get { return current; } }
            public CameraView View { get { return new CameraView(70f, 55f); } }

            public void Start() { }
            public void Stop() { }
            public Texture2D Crop(Detection box) { return null; }

            public void Tick(HudTime now)
            {
                if (!Idle()) return;
                current = fetched == 0 ? blank : code[fetched % 2];
                fetched++;
            }

            public void Dispose()
            {
                Object.Destroy(blank);
                foreach (Texture2D picture in code) Object.Destroy(picture);
            }
        }

        [UnityTest]
        public IEnumerator ACodeThatAppearsDuringASlowDecodeIsRead()
        {
            var app = Prepare();
            var feed = new LateCodeFeed();
            var release = new SemaphoreSlim(0);
            var decoder = new QrDecoder();
            var paired = new List<string>();
            int started = 0;
            var mode = new PairMode(VisorModeIds.Standard, (hud, idle) =>
            {
                feed.Idle = idle;
                return new PairSources
                {
                    Feed = feed,
                    Decode = (rgba, width, height, bottomUp) =>
                    {
                        Interlocked.Increment(ref started);
                        release.Wait(TimeSpan.FromSeconds(TimeoutSeconds));
                        return decoder.Read(rgba, width, height, bottomUp);
                    },
                    Pair = text => paired.Add(text),
                    Status = () => new PairStatus(PairStage.Connecting)
                };
            });
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => Volatile.Read(ref started) == 1);
                // Well past the decode interval, so that the next could start at once.
                yield return new WaitForSecondsRealtime(ShortWait);
                release.Release();
                yield return WaitFor(() => Volatile.Read(ref started) == 2);
                Assert.AreEqual(0, paired.Count, "The first picture is blank.");
                yield return new WaitForSecondsRealtime(ShortWait);
                release.Release();
                yield return WaitFor(() => paired.Count > 0);
                Assert.AreEqual(HudCode, paired[0]);
            }
            finally
            {
                release.Release(10);    // no worker is left waiting
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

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

        [UnityTest]
        public IEnumerator ReadsTheCodePairsOnceAndLeaves()
        {
            var app = Prepare();
            var fakes = new Fakes(HudCode);
            var mode = fakes.CreateMode(VisorModeIds.Standard);
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => fakes.Paired.Count > 0);
                Assert.AreEqual(HudCode, fakes.Paired[0]);
                Assert.IsTrue(fakes.BottomUp, "A texture's first row is the bottom one.");

                // Let the notices settle before the picture.
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Assert.AreEqual(1, fakes.Paired.Count, "One code should be paired with once.");
                Assert.AreEqual(PairState.Connecting, mode.State);
                Directory.CreateDirectory(ShotFolder);
                HudSmokeTests.Capture(app, ShotFolder + "/pair-mode.png");

                fakes.Status = new PairStatus(PairStage.Paired, "Paired with Test-PC");
                yield return WaitFor(() => app.Modes.Current.Id == VisorModeIds.Standard);
                AssertGone(app, fakes);
                Assert.AreEqual(0, app.Rig.ToolLayer.childCount);
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
                Assert.AreEqual(0, fakes.Aborted, "A finished attempt must not be aborted.");
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator AnotherCodeIsTurnedDown()
        {
            var app = Prepare();
            var fakes = new Fakes(OtherCode);
            var mode = fakes.CreateMode(VisorModeIds.Standard);
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => mode.State == PairState.NotHudCode);
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(PairState.NotHudCode, mode.State);
                Assert.AreEqual(0, fakes.Paired.Count);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator AFailureShowsTheReasonAndIsNotRetriedAtOnce()
        {
            var app = Prepare();
            var fakes = new Fakes(HudCode);
            var mode = fakes.CreateMode(VisorModeIds.Standard);
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => fakes.Paired.Count > 0);

                fakes.Status = new PairStatus(PairStage.Failed, "the PC did not answer");
                yield return WaitFor(() => mode.State == PairState.Failed);
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.AreEqual(PairState.Failed, mode.State);
                Assert.AreEqual("the PC did not answer", mode.Message);
                Assert.AreEqual(1, fakes.Paired.Count);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator CancelGoesBackToThePreviousMode()
        {
            var app = Prepare();
            var fakes = new Fakes(HudCode);
            try
            {
                app.Modes.Set(fakes.CreateMode(VisorModeIds.Scan));
                yield return WaitFor(() => fakes.Paired.Count > 0);

                Button cancel = null;
                foreach (var button in app.Rig.ToolPanel.GetComponentsInChildren<Button>())
                    if (button.name == "Button Cancel") cancel = button;
                Assert.IsNotNull(cancel, "There is no Cancel button.");
                cancel.onClick.Invoke();
                yield return null;

                Assert.AreEqual(VisorModeIds.Scan, app.Modes.Current.Id);
                AssertGone(app, fakes);
                Assert.AreEqual(1, fakes.Aborted, "Cancelling should stop the attempt.");
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator EditModeSuspendsAndNextLeaves()
        {
            var app = Prepare();
            var fakes = new Fakes(OtherCode);
            try
            {
                app.Modes.Set(fakes.CreateMode(VisorModeIds.Standard));
                yield return new WaitForSecondsRealtime(ShortWait);
                Assert.IsTrue(fakes.Feed.Running);

                app.Edit.Enter();
                yield return null;
                yield return null;
                Assert.IsFalse(fakes.Feed.Running, "A suspended mode should stop the camera.");
                Assert.AreEqual(0, app.Rig.ToolLayer.childCount);
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);

                app.Edit.Exit();
                yield return null;
                yield return null;
                Assert.IsTrue(fakes.Feed.Running);
                Assert.Greater(app.Rig.ToolLayer.childCount, 0);
                Assert.Greater(app.Rig.ToolPanel.childCount, 0);

                app.Modes.Next();
                Assert.AreEqual(VisorModeIds.Standard, app.Modes.Current.Id);
                AssertGone(app, fakes);
                Assert.AreEqual(0, app.Rig.ToolLayer.childCount);
                Assert.AreEqual(0, app.Rig.ToolPanel.childCount);
            }
            finally
            {
                app.Edit.Exit();
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        [UnityTest]
        public IEnumerator ACameraProblemIsShown()
        {
            var app = Prepare();
            var fakes = new Fakes(HudCode);
            fakes.Feed.Trouble = "Camera access was refused.";
            var mode = fakes.CreateMode(VisorModeIds.Standard);
            try
            {
                app.Modes.Set(mode);
                yield return WaitFor(() => mode.State == PairState.CameraUnavailable);
                Assert.AreEqual("Camera access was refused.", mode.Message);
                Assert.AreEqual(0, fakes.Paired.Count);
            }
            finally
            {
                app.Modes.Set(VisorModeIds.Standard);
            }
        }

        static HudApp Prepare()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");
            app.SwitchProfile("workbench");
            app.Modes.Set(VisorModeIds.Standard);
            return app;
        }

        /// <summary>Decoding runs on a worker, so the tests wait for what it leads to.</summary>
        static IEnumerator WaitFor(Func<bool> done)
        {
            float until = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!done() && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(done(), "Timed out.");
        }

        /// <summary>By name, because the mode returned to may draw on the same canvases.</summary>
        static void AssertGone(HudApp app, Fakes fakes)
        {
            Assert.IsNull(app.Rig.ToolLayer.Find("Pair overlay"));
            Assert.IsNull(app.Rig.ToolPanel.Find("Pair dialog"));
            Assert.IsFalse(fakes.Feed.Running, "Leaving should stop the camera.");
            Assert.IsTrue(fakes.Feed.Disposed);
        }
    }
}
