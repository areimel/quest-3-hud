using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The controller models in the real scene. Meta's files are optional, so the tests that need
    /// them are ignored on a clone that has not fetched them.
    /// </summary>
    public sealed class ControllerTests
    {
        const string MissingMessage = "[HUD] Meta controller models not found; run tools/fetch-meta-controllers.sh";
        static readonly string[] Parameters = { "Button 1", "Button 2", "Button 3", "Trigger", "Grip", "Joy X", "Joy Y" };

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

        static bool FilesPresent
        {
            get { return Resources.Load<GameObject>(ControllerModels.DefaultFolder + "/MetaQuestTouchPlus_Left") != null; }
        }

        [UnityTest]
        public IEnumerator Models_Fall_Back_When_Files_Are_Missing()
        {
            var app = HudApp.Instance;
            var templates = new List<bool>();
            foreach (var visual in Visuals()) templates.Add(visual.Find("UniversalController").gameObject.activeSelf);
            if (!FilesPresent)
            {
                Assert.IsFalse(app.Controllers.UsingMetaModels);
                CollectionAssert.AreEqual(new[] { true, true }, templates);
            }

            int logged = 0;
            Application.LogCallback count = (message, trace, type) => { if (message == MissingMessage) logged++; };
            Application.logMessageReceived += count;
            try
            {
                // A folder that does not exist stands in for a clone without the files.
                var models = new ControllerModels(app, "NoSuchControllerFolder");
                models.Apply(Color.cyan);
                models.Apply(Color.cyan);
                yield return null;

                Assert.IsFalse(models.UsingMetaModels);
                Assert.AreEqual(1, logged);
                int i = 0;
                foreach (var visual in Visuals())
                    Assert.AreEqual(templates[i++], visual.Find("UniversalController").gameObject.activeSelf);
                models.Dispose();
            }
            finally { Application.logMessageReceived -= count; }
        }

        [UnityTest]
        public IEnumerator Meta_Models_Replace_The_Template()
        {
            if (!FilesPresent) Assert.Ignore("Meta's controller files have not been fetched.");
            var app = HudApp.Instance;
            Assert.IsTrue(app.Controllers.UsingMetaModels);
            Show();
            yield return null;
            Show();

            foreach (var visual in Visuals())
            {
                Assert.IsFalse(visual.Find("UniversalController").gameObject.activeSelf, visual.name);
                var controller = visual.GetComponentInChildren<ControllerVisual>(true);
                Assert.IsNotNull(controller, visual.name);
                var names = new List<string>();
                foreach (var parameter in controller.GetComponent<Animator>().parameters) names.Add(parameter.name);
                CollectionAssert.IsSubsetOf(Parameters, names, visual.name);
                // Primary, secondary, stick and trigger: a mark is missing if its bone was not found.
                Assert.AreEqual(4, controller.GetComponentsInChildren<SpriteRenderer>(true).Length, visual.name);
            }
        }

        [UnityTest]
        public IEnumerator Controllers_Shot() { yield return Shot("controllers.png", false); }

        /// <summary>The see-through look of a development build started with tools/deploy.sh --align.</summary>
        [UnityTest]
        public IEnumerator Alignment_Shot()
        {
            if (!FilesPresent) Assert.Ignore("Meta's controller files have not been fetched.");
            yield return Shot("controllers-align.png", true);
        }

        static IEnumerator Shot(string file, bool align)
        {
            var app = HudApp.Instance;
            var view = align ? new ControllerAlignmentView() : null;
            if (align)
                foreach (var visual in Visuals())
                    view.Attach(visual.GetComponentInChildren<ControllerVisual>(true).gameObject, visual.name.StartsWith("Left"));
            app.SwitchProfile("workbench");
            yield return new WaitForSecondsRealtime(1.6f);
            LogAssert.ignoreFailingMessages = true;
            Show();
            yield return null;
            Show();

            // Tipped so that the faces of the controllers look back at the camera.
            var rig = app.Rig.transform;
            float tip = app.Controllers.UsingMetaModels ? -110f : -50f;
            foreach (var visual in Visuals())
            {
                float side = visual.name.StartsWith("Left") ? -0.09f : 0.09f;
                visual.parent.SetPositionAndRotation(rig.TransformPoint(new Vector3(side, -0.07f, 0.3f)),
                    rig.rotation * Quaternion.Euler(tip, 0f, 0f));
                // Every mark lit, so that the picture shows where they sit.
                foreach (var mark in visual.GetComponentsInChildren<SpriteRenderer>(true)) mark.enabled = true;
            }
            Directory.CreateDirectory("Logs/shots");
            HudSmokeTests.Capture(app, "Logs/shots/" + file, 45f);
            if (view != null) view.Dispose();
            LogAssert.ignoreFailingMessages = false;
        }

        /// <summary>The left visual, then the right one, whether or not they are switched on.</summary>
        static List<Transform> Visuals()
        {
            var found = new List<Transform>();
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (string name in new[] { "Left Controller Visual", "Right Controller Visual" })
                foreach (var candidate in all)
                    if (candidate.name == name) { found.Add(candidate); break; }
            Assert.AreEqual(2, found.Count, "The scene should have both controller visuals.");
            return found;
        }

        // Without a controller the scene leaves these switched off.
        static void Show()
        {
            foreach (var visual in Visuals())
                for (var t = visual; t != null; t = t.parent) t.gameObject.SetActive(true);
        }
    }
}
