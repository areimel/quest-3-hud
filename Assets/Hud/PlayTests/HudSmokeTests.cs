using System.Collections;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// Runs the real HUD scene without a headset: every profile and theme must build without errors,
    /// and a picture of each is saved to Logs/shots so the layout can be reviewed on the desktop.
    /// Run with: tools/test.sh PlayMode
    /// </summary>
    public sealed class HudSmokeTests
    {
        const string ShotFolder = "Logs/shots";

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
        public IEnumerator EveryProfileBuildsItsWidgets()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app, "HudBootstrap should have created the HUD.");

            foreach (string id in app.Profiles.Ids)
            {
                app.SwitchProfile(id);
                yield return null;
                yield return null;

                int expected = 0;
                foreach (var spec in SlotLayout.All)
                {
                    var placement = app.Active.At(spec.Id);
                    bool shouldShow = placement != null && WidgetRegistry.Fits(placement.Widget, spec.Id);
                    if (shouldShow) expected++;
                    Assert.AreEqual(shouldShow, app.Rig.Slot(spec.Id).childCount > 0,
                        "Profile '" + id + "', slot " + spec.Id + ": widget presence is wrong.");
                    if (placement != null)
                        Assert.IsNotNull(WidgetRegistry.Find(placement.Widget),
                            "Profile '" + id + "' uses unknown widget '" + placement.Widget + "'.");
                }
                Assert.AreEqual(expected, app.WidgetCount, "Profile '" + id + "' built the wrong number of widgets.");
            }
        }

        [UnityTest]
        public IEnumerator EveryThemeRendersEveryProfile()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app);
            Directory.CreateDirectory(ShotFolder);

            foreach (string id in app.Profiles.Ids)
            {
                app.SwitchProfile(id);
                // Long enough for the entrance fade and for timers and clocks to tick.
                yield return new WaitForSecondsRealtime(1.2f);
                Capture(app, ShotFolder + "/profile-" + id + ".png");
            }

            string original = app.Active.ThemeId;
            foreach (string themeId in app.Themes.Ids)
            {
                app.SetTheme(themeId);
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.AreEqual(themeId, app.Active.ThemeId);
                Capture(app, ShotFolder + "/theme-" + themeId + ".png");
            }
            app.SetTheme(original);
            app.ResetActiveProfile();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EditModeOpensAndCloses()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app);
            app.SwitchProfile(app.Profiles.Ids[0]);
            yield return null;

            app.Edit.Enter();
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(app.Edit.IsActive);
            Directory.CreateDirectory(ShotFolder);
            Capture(app, ShotFolder + "/edit-mode.png");

            app.Edit.Exit();
            yield return null;
            Assert.IsFalse(app.Edit.IsActive);
        }

        /// <summary>Renders the HUD from the wearer's viewpoint over a mid-grey stand-in for the room.</summary>
        static void Capture(HudApp app, string path)
        {
            const int width = 1600, height = 1200;
            var go = new GameObject("Shot camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.42f, 0.40f, 0.37f, 1f);
            camera.fieldOfView = 62f;
            camera.nearClipPlane = 0.05f;
            // Look slightly down: the HUD's vertical range is +10 to -30 degrees.
            go.transform.SetPositionAndRotation(app.Rig.transform.position, app.Rig.transform.rotation * Quaternion.Euler(10f, 0f, 0f));

            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;

            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = null;
            Object.Destroy(image);
            Object.Destroy(target);
            Object.Destroy(go);
        }
    }
}
