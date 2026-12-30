using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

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
        const float NormalView = 62f, WideView = 95f;
        /// <summary>Longer than the slowest theme's entrance, and enough for timers and clocks to tick.</summary>
        const float SettleSeconds = 1.6f;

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
                foreach (var spec in SectionLayout.All)
                {
                    int here = 0;
                    foreach (var group in app.Active.GroupsIn(spec.Id))
                    {
                        foreach (var placement in group.Widgets)
                        {
                            float width, height;
                            Assert.IsTrue(WidgetRegistry.Fit(placement.Widget, spec.Form, out width, out height),
                                "Profile '" + id + "': '" + placement.Widget + "' cannot be shown in " + spec.Id + ".");
                            here++;
                        }
                    }
                    expected += here;
                    Assert.AreEqual(here, app.Rig.Section(spec.Id).childCount,
                        "Profile '" + id + "', section " + spec.Id + ": wrong number of widgets.");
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
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Capture(app, ShotFolder + "/profile-" + id + ".png");
                Capture(app, ShotFolder + "/visor-" + id + "-wide.png", WideView);
            }

            string original = app.Active.ThemeId;
            foreach (string themeId in app.Themes.Ids)
            {
                app.SetTheme(themeId);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                Assert.AreEqual(themeId, app.Active.ThemeId);
                Capture(app, ShotFolder + "/theme-" + themeId + ".png");
            }
            app.SetTheme(original);
            app.ResetActiveProfile();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EditModeMovesAGroup()
        {
            var app = HudApp.Instance;
            Assert.IsNotNull(app);
            // Shipped with notes on the left; the resources on the right make way for them here.
            app.SwitchProfile("workbench");
            Assert.IsTrue(app.ResetActiveProfile());
            Assert.AreEqual(1, app.Active.Groups.RemoveAll(shipped => shipped.Section == "Right"));
            app.Rebuild();
            yield return null;

            try
            {
                app.Edit.Enter();
                Assert.IsTrue(app.Edit.IsActive);
                Assert.AreEqual(0, app.Rig.transform.Find("Visor/Notice line").childCount,
                    "The profile notice should be cleared.");
                foreach (var spec in SectionLayout.All)
                {
                    var overlay = app.Edit.Overlay(spec.Id);
                    if (spec.OverlayOnly) Assert.IsNull(overlay, "The centre belongs to the settings.");
                    else Assert.IsTrue(overlay != null && overlay.gameObject.activeInHierarchy, "No overlay for " + spec.Id);
                }
                Assert.IsFalse(app.Rig.Section(SectionId.Left).GetComponent<CanvasGroup>().interactable);

                var group = new List<WidgetGroup>(app.Active.GroupsIn(SectionId.Left))[0];
                app.Edit.Select(group.Id);
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.IsTrue(HasButton(app, SectionId.Left, "Move"));
                Directory.CreateDirectory(ShotFolder);
                Capture(app, ShotFolder + "/edit-mode.png");

                app.Edit.StartMove();
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.IsTrue(HasButton(app, SectionId.Left, "Cancel"));
                Assert.IsTrue(HasButton(app, SectionId.Right, "Place here"));
                Assert.IsFalse(HasButton(app, SectionId.TopCenter, "Place here"), "Notes has no strip layout.");
                Capture(app, ShotFolder + "/edit-move.png");

                int rebuilds = 0;
                System.Action count = () => rebuilds++;
                app.Rebuilt += count;
                Assert.IsFalse(app.Edit.Place(SectionId.TopCenter).Ok);
                Assert.AreEqual(0, rebuilds, "A refused move should change nothing.");
                Assert.IsTrue(app.Edit.IsMoving, "Another section can still be picked.");
                Assert.IsTrue(app.Edit.Place(SectionId.Right).Ok);
                app.Rebuilt -= count;

                Assert.AreEqual(1, rebuilds);
                Assert.AreEqual("Right", group.Section);
                Assert.AreEqual(0, app.Rig.Section(SectionId.Left).childCount);
                Assert.AreEqual(1, app.Rig.Section(SectionId.Right).childCount);
                Assert.IsNull(app.Edit.Selected);
                Assert.IsFalse(app.Rig.Section(SectionId.Right).GetComponent<CanvasGroup>().interactable,
                    "Widgets should stay inactive after a rebuild.");

                app.Edit.Exit();
                yield return null;
                Assert.IsFalse(app.Edit.IsActive);
                Assert.IsFalse(app.Edit.Overlay(SectionId.Right).gameObject.activeSelf);
                Assert.IsTrue(app.Rig.Section(SectionId.Right).GetComponent<CanvasGroup>().interactable);
            }
            finally
            {
                app.Edit.Exit();
                app.ResetActiveProfile();
            }
        }

        static bool HasButton(HudApp app, SectionId section, string label)
        {
            foreach (var button in app.Edit.Overlay(section).GetComponentsInChildren<Button>())
                if (button.name == "Button " + label) return true;
            return false;
        }

        [Test]
        public void EveryWidgetFitsAloneInEverySectionOfItsForms()
        {
            foreach (var widget in WidgetRegistry.All)
            {
                foreach (var spec in SectionLayout.All)
                {
                    float width, height;
                    if (spec.OverlayOnly || !WidgetRegistry.Fit(widget.Id, spec.Form, out width, out height)) continue;
                    Assert.IsNotNull(SectionFlow.Arrange(spec, new[] { new FlatRect(0f, 0f, width, height) }),
                        widget.Id + " does not fit in " + spec.Id);
                }
            }
        }

        [UnityTest]
        public IEnumerator RayHitsABentButtonWhereItIsDrawn()
        {
            var app = HudApp.Instance;
            app.SwitchProfile("workbench");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            Assert.IsNotNull(EventSystem.current, "The scene should have an event system.");
            Assert.Greater(VisorRaycaster.Radius, 0f, "The HUD is being drawn flat.");

            // A side section, where the flat and curved positions are furthest apart.
            var section = app.Rig.Section(SectionId.Left);
            var button = section.GetComponentInChildren<Button>();
            Assert.IsNotNull(button, "The notes widget should have a button.");
            var rect = (RectTransform)button.transform;
            Vector3 flat = VisorRaycaster.WorldToSurface.MultiplyPoint3x4(rect.TransformPoint(rect.rect.center));
            var bent = VisorSurface.Bend(flat.x * VisorSurface.UnitsPerMetre, flat.y * VisorSurface.UnitsPerMetre,
                flat.z, VisorRaycaster.Radius);
            Vector3 target = VisorRaycaster.SurfaceToWorld.MultiplyPoint3x4(new Vector3(bent.X, bent.Y, bent.Z));
            Vector3 eye = app.Rig.transform.position;

            var ray = new TrackedDeviceEventData(EventSystem.current)
            {
                rayPoints = new List<Vector3> { eye, eye + (target - eye) * 2f },
                layerMask = ~0
            };
            var results = new List<RaycastResult>();
            section.GetComponent<VisorRaycaster>().Raycast(ray, results);

            var hit = results.Find(r => r.gameObject.transform.IsChildOf(rect));
            Assert.IsNotNull(hit.gameObject, "The ray missed the button; it hit " + results.Count + " other elements.");
            Assert.Less(Vector3.Distance(hit.worldPosition, target), 0.002f, "The hit should be on the curved glass.");
        }

        [UnityTest]
        public IEnumerator AlertTakesTheCentreAndANoticeDoesNotReplaceIt()
        {
            var app = HudApp.Instance;
            app.SwitchProfile("workbench");
            yield return null;
            Assert.AreEqual(0, app.Rig.CentreZone.childCount, "A profile notice must stay out of the centre.");

            app.Alerts.Alert("Timer", "Time's up");
            yield return new WaitForSecondsRealtime(SettleSeconds);
            app.Alerts.Notify("Routine");
            Assert.IsTrue(app.Alerts.IsAlerting);
            Assert.Greater(app.Rig.CentreZone.childCount, 0);
            Directory.CreateDirectory(ShotFolder);
            Capture(app, ShotFolder + "/alert.png");

            app.Alerts.Acknowledge();
            Assert.IsFalse(app.Alerts.IsAlerting);
            Assert.AreEqual(0, app.Rig.CentreZone.childCount);
            app.Alerts.Acknowledge();
        }

        /// <summary>Renders the HUD from the wearer's viewpoint over a mid-grey stand-in for the room.</summary>
        internal static void Capture(HudApp app, string path, float fieldOfView = NormalView)
        {
            const int width = 1600, height = 1200;
            var go = new GameObject("Shot camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.42f, 0.40f, 0.37f, 1f);
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = 0.05f;
            // Unity's simulated room may or may not have loaded by now; the pictures leave it out.
            camera.cullingMask = ~LayerMask.GetMask("XR Simulation");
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
