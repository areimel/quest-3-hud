using System.Collections;
using Hud.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// The settings panel's slider, driven by made-up pointer events on the curved visor, and the
    /// effect levels. Every test puts back the preferences it changed.
    /// </summary>
    public sealed class SliderTests
    {
        const int DisplayPagesBefore = 2;
        const float Tolerance = 0.001f;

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
        public IEnumerator ADragCommitsOnReleaseOnly()
        {
            var app = Prepare();
            float original = app.State.Brightness;
            try
            {
                app.State.Brightness = AppState.MaxBrightness;
                yield return OpenDisplayPage(app);
                var slider = Brightness(app);
                var pointer = Pointer();

                Aim(pointer, slider, 0.5f);
                slider.OnInitializePotentialDrag(pointer);
                Assert.IsFalse(pointer.useDragThreshold);
                slider.OnPointerDown(pointer);
                Aim(pointer, slider, 0f);
                slider.OnDrag(pointer);
                Assert.AreEqual(AppState.MinBrightness, slider.Value, Tolerance);
                Assert.AreEqual(AppState.MaxBrightness, app.State.Brightness, "A drag alone should change nothing.");

                pointer.pointerCurrentRaycast = new RaycastResult();
                slider.OnDrag(pointer);
                Assert.AreEqual(AppState.MinBrightness, slider.Value, Tolerance, "A lost ray keeps the last value.");

                slider.OnPointerUp(pointer);
                Assert.AreEqual(AppState.MinBrightness, app.State.Brightness, Tolerance);

                Press(Panel(app), "Button +", 1);
                Assert.AreEqual(0.4f, app.State.Brightness, Tolerance, "A step button commits at once.");
            }
            finally
            {
                Restore(app, () => app.State.Brightness = original);
            }
        }

        [UnityTest]
        public IEnumerator ADisabledSliderDropsItsDrag()
        {
            var app = Prepare();
            float original = app.State.Brightness;
            try
            {
                app.State.Brightness = AppState.MaxBrightness;
                yield return OpenDisplayPage(app);
                var slider = Brightness(app);
                var pointer = Pointer();

                Aim(pointer, slider, 0f);
                slider.OnPointerDown(pointer);
                slider.gameObject.SetActive(false);
                Assert.AreEqual(AppState.MaxBrightness, slider.Value, Tolerance);
                slider.OnPointerUp(pointer);
                Assert.AreEqual(AppState.MaxBrightness, app.State.Brightness);
            }
            finally
            {
                Restore(app, () => app.State.Brightness = original);
            }
        }

        [Test]
        public void SnappingKeepsAnUnevenMaximumAsAStop()
        {
            Assert.AreEqual(1.3f, HudSlider.Snap(1.32f, 0.6f, 1.37f, 0.1f), Tolerance);
            Assert.AreEqual(1.37f, HudSlider.Snap(1.35f, 0.6f, 1.37f, 0.1f), Tolerance);
            Assert.AreEqual(1.37f, HudSlider.Snap(2f, 0.6f, 1.37f, 0.1f), Tolerance);
            Assert.AreEqual(0.6f, HudSlider.Snap(0f, 0.6f, 1.37f, 0.1f), Tolerance);
        }

        [Test]
        public void ToFlatWorldUndoesTheBend()
        {
            var toSurfaceBefore = VisorRaycaster.WorldToSurface;
            var toWorldBefore = VisorRaycaster.SurfaceToWorld;
            float radiusBefore = VisorRaycaster.Radius;
            try
            {
                var toWorld = Matrix4x4.TRS(new Vector3(0.2f, 1.5f, -0.3f), Quaternion.Euler(10f, 35f, 0f),
                    Vector3.one * 1.4f);
                VisorRaycaster.SetSurface(toWorld.inverse, toWorld, 0.8f);

                var bent = VisorSurface.Bend(160f, -90f, -0.08f, 0.8f);
                var flat = VisorRaycaster.ToFlatWorld(toWorld.MultiplyPoint3x4(new Vector3(bent.X, bent.Y, bent.Z)));
                var expected = toWorld.MultiplyPoint3x4(new Vector3(0.16f, -0.09f, -0.08f));
                Assert.Less(Vector3.Distance(expected, flat), 0.0001f);

                VisorRaycaster.SetSurface(toWorld.inverse, toWorld, 0f);
                Assert.AreEqual(expected, VisorRaycaster.ToFlatWorld(expected), "A flat HUD is left alone.");
            }
            finally
            {
                VisorRaycaster.SetSurface(toSurfaceBefore, toWorldBefore, radiusBefore);
            }
        }

        [UnityTest]
        public IEnumerator AnEffectLevelRowChangesThePreference()
        {
            var app = Prepare();
            var glow = app.State.Glow;
            bool effects = app.State.EffectsEnabled;
            var holder = Ui.Node(app.Rig.transform, "Test rows");
            try
            {
                app.State.EffectsEnabled = true;
                app.State.Glow = EffectLevel.Full;
                var page = new EffectsSettingsPage(app);

                Render(app, page, holder);
                RowButton(holder, "Glow").onClick.Invoke();
                Assert.AreEqual(EffectLevel.Off, app.State.Glow);
                Render(app, page, holder);
                RowButton(holder, "Glow").onClick.Invoke();
                Assert.AreEqual(EffectLevel.Low, app.State.Glow);

                app.State.EffectsEnabled = false;
                Render(app, page, holder);
                Assert.IsFalse(RowButton(holder, "Glow").IsInteractable(), "Dimmed while effects are off.");
                yield return null;
            }
            finally
            {
                Ui.Remove(holder);
                Restore(app, () =>
                {
                    app.State.Glow = glow;
                    app.State.EffectsEnabled = effects;
                });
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

        static void Restore(HudApp app, System.Action put)
        {
            app.Edit.Exit();
            put();
            app.MarkStateDirty();
            app.Rebuild();
        }

        static Transform Panel(HudApp app) { return app.Rig.transform.Find("Visor/Settings"); }

        static IEnumerator OpenDisplayPage(HudApp app)
        {
            app.Edit.Enter();
            for (int i = 0; i < DisplayPagesBefore; i++)
            {
                yield return null;
                Press(Panel(app), "Button More", 0);
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        /// <summary>The second slider of the display page, under the curve's.</summary>
        static HudSlider Brightness(HudApp app)
        {
            var sliders = Panel(app).GetComponentsInChildren<HudSlider>();
            Assert.AreEqual(2, sliders.Length, "The third page should be the display's.");
            Assume.That(sliders[1].Track.lossyScale.x, Is.GreaterThan(0f), "the HUD was never placed");
            return sliders[1];
        }

        static PointerEventData Pointer()
        {
            return new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, pointerId = 1 };
        }

        /// <summary>Puts the pointer on the glass where a share of the slider's track is drawn.</summary>
        static void Aim(PointerEventData pointer, HudSlider slider, float along)
        {
            var rect = slider.Track.rect;
            var point = slider.Track.TransformPoint(new Vector3(Mathf.Lerp(rect.xMin, rect.xMax, along), rect.center.y));
            if (VisorRaycaster.Radius > 0f)
            {
                var flat = VisorRaycaster.WorldToSurface.MultiplyPoint3x4(point);
                var bent = VisorSurface.Bend(flat.x * VisorSurface.UnitsPerMetre, flat.y * VisorSurface.UnitsPerMetre,
                    flat.z, VisorRaycaster.Radius);
                point = VisorRaycaster.SurfaceToWorld.MultiplyPoint3x4(new Vector3(bent.X, bent.Y, bent.Z));
            }
            pointer.pointerCurrentRaycast = new RaycastResult
            {
                gameObject = slider.gameObject,
                module = slider.GetComponentInParent<VisorRaycaster>(),
                worldPosition = point
            };
        }

        static void Render(HudApp app, ISettingsPage page, RectTransform holder)
        {
            Ui.Clear(holder);
            var column = app.Ui.Column(holder, 0f);
            var rows = new SettingsRows(app.Ui, column, 80f, 200f, page.Disarm);
            foreach (var row in page.Rows()) row(rows);
        }

        /// <summary>The button on the row with this label.</summary>
        static Button RowButton(Transform parent, string label)
        {
            foreach (var text in parent.GetComponentsInChildren<TMP_Text>())
                if (text.text == label) return text.transform.parent.GetComponentInChildren<Button>();
            Assert.Fail("There is no '" + label + "' row.");
            return null;
        }

        /// <summary>Presses one of the buttons of a name, counted from the top.</summary>
        static void Press(Transform parent, string name, int which)
        {
            foreach (var button in parent.GetComponentsInChildren<Button>())
            {
                if (button.name != name || which-- > 0) continue;
                button.onClick.Invoke();
                return;
            }
            Assert.Fail("There is no '" + name + "' to press.");
        }
    }
}
