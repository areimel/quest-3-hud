using System.Collections;
using System.Reflection;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Hud.PlayTests
{
    /// <summary>
    /// The rays and landing dots on the real scene. With no headset, a controller is switched on by hand
    /// and its ray is cast from a transform the test aims.
    /// </summary>
    public sealed class PointerTests
    {
        const string ShotFolder = "Logs/shots";
        const float SettleSeconds = 1.6f, AimSeconds = 0.6f;
        const int SettleDraws = 240;

        Transform aim;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
            HudApp.Instance.SwitchProfile("workbench");
            // The visor is published only once the HUD has been placed, and entrances move things.
            yield return new WaitForSecondsRealtime(SettleSeconds);
        }

        [UnityTest]
        public IEnumerator Every_Interactor_Has_A_Cursor()
        {
            var interactors = Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var cursors = HudApp.Instance.Pointers.Cursors;
            Assert.Greater(cursors.Count, 0);
            Assert.AreEqual(interactors.Length, cursors.Count);
            foreach (var interactor in interactors) Assert.IsNotNull(CursorOf(interactor), interactor.name);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Line_Stays_Visible_To_The_Hit()
        {
            foreach (var line in Lines())
            {
                Assert.GreaterOrEqual(line.uiHitProperties.gradient.Evaluate(1f).a, 0.75f);
                Assert.AreEqual(1f, line.uiHitProperties.lineBendRatio);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Idle_Line_Is_A_Faint_Stub()
        {
            foreach (var line in Lines())
            {
                var interactor = line.GetComponentInParent<NearFarInteractor>(true);
                bool hand = CursorOf(interactor).IsHand;
                Assert.AreEqual(interactor.transform.parent.name.Contains("Hand"), hand);
                Assert.AreEqual(hand ? 0.15f : 0.2f, line.restingVisualLineLength, 1e-5f);
                Assert.AreEqual(0f, line.noValidHitProperties.gradient.Evaluate(1f).a, 1e-3f);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator GlassHit_Lands_On_The_Bent_Glass()
        {
            var app = HudApp.Instance;
            Assert.Greater(VisorRaycaster.Radius, 0f, "The HUD is being drawn flat.");
            Vector3 target = OnGlass((RectTransform)app.Rig.Section(SectionId.Left));
            Vector3 eye = Camera.main.transform.position;

            Vector3 position, normal;
            Assert.IsTrue(VisorRaycaster.TryGlassHit(eye, target - eye, out position, out normal));
            Assert.Less(Vector3.Distance(position, target), 0.002f);
            Assert.Greater(Vector3.Dot(normal, eye - position), 0f, "The normal should face the wearer.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator GlassHit_Misses_Outside_The_Hud()
        {
            Vector3 aside = HudApp.Instance.Rig.transform.rotation * Quaternion.Euler(10f, 60f, 0f) * Vector3.forward;
            Vector3 position, normal;
            Assert.IsFalse(VisorRaycaster.TryGlassHit(Camera.main.transform.position, aside, out position, out normal));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GlassHit_Is_False_When_Flat()
        {
            var app = HudApp.Instance;
            Vector3 eye = Camera.main.transform.position;
            Vector3 towards = OnGlass((RectTransform)app.Rig.Section(SectionId.Left)) - eye;
            Matrix4x4 worldToSurface = VisorRaycaster.WorldToSurface, surfaceToWorld = VisorRaycaster.SurfaceToWorld;
            float radius = VisorRaycaster.Radius;
            try
            {
                VisorRaycaster.SetSurface(worldToSurface, surfaceToWorld, 0f);
                Vector3 position, normal;
                Assert.IsFalse(VisorRaycaster.TryGlassHit(eye, towards, out position, out normal));
            }
            finally
            {
                VisorRaycaster.SetSurface(worldToSurface, surfaceToWorld, radius);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Cursor_Hides_When_Interactor_Is_Disabled()
        {
            var interactor = Controller();
            var cursor = CursorOf(interactor);
            yield return Aim(OnGlass((RectTransform)HudApp.Instance.Rig.Section(SectionId.Left)));
            Assert.AreNotEqual(PointerTarget.None, cursor.Target);
            Assert.IsTrue(cursor.GetComponent<MeshRenderer>().enabled);

            interactor.gameObject.SetActive(false);
            yield return null;
            Assert.AreEqual(PointerTarget.None, cursor.Target);
            Assert.IsFalse(cursor.GetComponent<MeshRenderer>().enabled);
        }

        [UnityTest]
        public IEnumerator Pointers_Survive_Rebuild()
        {
            var app = HudApp.Instance;
            int count = app.Pointers.Cursors.Count;
            app.Rebuild();
            yield return null;

            Assert.AreEqual(count, app.Pointers.Cursors.Count);
            foreach (var cursor in app.Pointers.Cursors) Assert.IsTrue(cursor != null && cursor.Interactor != null);
            foreach (var line in Lines())
            {
                Assert.AreEqual(1f, line.uiHitProperties.lineBendRatio);
                Assert.GreaterOrEqual(line.uiHitProperties.gradient.Evaluate(1f).a, 0.75f);
            }
        }

        [UnityTest]
        public IEnumerator Pointer_Shots()
        {
            var app = HudApp.Instance;
            var cursor = CursorOf(Controller());
            Directory.CreateDirectory(ShotFolder);

            var button = app.Rig.Section(SectionId.Left).GetComponentInChildren<Button>();
            Assert.IsNotNull(button, "The notes widget should have a button.");
            yield return Aim(OnGlass((RectTransform)button.transform));
            Assert.AreEqual(PointerTarget.Control, cursor.Target);
            Shot(cursor, "pointer-hit.png");

            // The timer's button, at the bottom edge of the view.
            var corner = app.Rig.Section(SectionId.BottomCenter).GetComponentInChildren<Button>();
            Assert.IsNotNull(corner, "Workbench should have a button in the bottom section.");
            yield return Aim(OnGlass((RectTransform)corner.transform));
            Assert.AreEqual(PointerTarget.Control, cursor.Target);
            Shot(cursor, "pointer-edge.png");

            // The centre holds nothing while no alert is up, so this is bare glass.
            yield return Aim(OnGlass(app.Rig.CentreZone, SectionLayout.Get(SectionId.Centre)));
            Assert.AreEqual(PointerTarget.Glass, cursor.Target);

            yield return Aim(aim.position + app.Rig.transform.rotation * Quaternion.Euler(10f, 60f, 0f) * Vector3.forward);
            Assert.AreEqual(PointerTarget.None, cursor.Target);
            Shot(cursor, "pointer-idle.png");
        }

        // ---- Helpers ----------------------------------------------------------------------

        /// <summary>
        /// XRI draws its line in a before-render callback, which never runs without a headset display,
        /// so a picture has to ask for the line itself.
        /// </summary>
        static void Shot(PointerCursor cursor, string name)
        {
            var draw = typeof(CurveVisualController).GetMethod("UpdateLineVisual", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(draw, "XRI's line visual should still have UpdateLineVisual.");
            foreach (var line in cursor.Interactor.GetComponentsInChildren<CurveVisualController>(true))
            {
                // Its length, width and colour ease in over several draws.
                for (int i = 0; line.isActiveAndEnabled && i < SettleDraws; i++) draw.Invoke(line, null);
            }
            HudSmokeTests.Capture(HudApp.Instance, ShotFolder + "/" + name);
        }

        static CurveVisualController[] Lines()
        {
            var lines = Object.FindObjectsByType<CurveVisualController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(lines.Length, 0);
            return lines;
        }

        static PointerCursor CursorOf(NearFarInteractor interactor)
        {
            foreach (var cursor in HudApp.Instance.Pointers.Cursors)
                if (cursor.Interactor == interactor) return cursor;
            return null;
        }

        /// <summary>Switches the right controller on and takes its ray over.</summary>
        NearFarInteractor Controller()
        {
            // It would switch the untracked controller off again.
            var modality = Object.FindAnyObjectByType<XRInputModalityManager>(FindObjectsInactive.Include);
            if (modality != null) modality.enabled = false;

            NearFarInteractor found = null;
            foreach (var cursor in HudApp.Instance.Pointers.Cursors)
                if (!cursor.IsHand && cursor.Interactor.transform.parent.name.Contains("Right")) found = cursor.Interactor;
            Assert.IsNotNull(found, "The rig should have a right controller interactor.");

            var controller = found.transform.parent;
            foreach (var behaviour in controller.GetComponentsInChildren<Behaviour>(true))
                if (behaviour.GetType().Name == "TrackedPoseDriver") behaviour.enabled = false;
            controller.gameObject.SetActive(true);
            found.gameObject.SetActive(true);

            var rig = HudApp.Instance.Rig.transform;
            controller.SetPositionAndRotation(rig.position + rig.rotation * new Vector3(0.2f, -0.3f, 0.25f), rig.rotation);
            aim = new GameObject("Test aim").transform;
            aim.position = controller.position;

            var caster = found.farInteractionCaster as InteractionCasterBase;
            Assert.IsNotNull(caster);
            caster.enableStabilization = false;
            caster.castOrigin = aim;
            foreach (var line in found.GetComponentsInChildren<CurveVisualController>(true)) line.lineOriginTransform = aim;
            return found;
        }

        IEnumerator Aim(Vector3 target)
        {
            aim.rotation = Quaternion.LookRotation(target - aim.position);
            yield return new WaitForSecondsRealtime(AimSeconds);
        }

        /// <summary>Where the centre of a flat rectangle of the HUD is drawn on the curved glass.</summary>
        static Vector3 OnGlass(RectTransform rect)
        {
            Vector3 flat = VisorRaycaster.WorldToSurface.MultiplyPoint3x4(rect.TransformPoint(rect.rect.center));
            return Bent(flat.x * VisorSurface.UnitsPerMetre, flat.y * VisorSurface.UnitsPerMetre, flat.z);
        }

        /// <summary>The same for a section's place on the visor, when its canvas is not on the visor plane.</summary>
        static Vector3 OnGlass(RectTransform zone, SectionSpec spec)
        {
            float scale = zone.localScale.x / Ui.MetresPerUnit;
            return Bent(spec.Rect.X * scale, spec.Rect.Y * scale, 0f);
        }

        static Vector3 Bent(float u, float v, float depth)
        {
            var bent = VisorSurface.Bend(u, v, depth, VisorRaycaster.Radius);
            return VisorRaycaster.SurfaceToWorld.MultiplyPoint3x4(new Vector3(bent.X, bent.Y, bent.Z));
        }
    }
}
