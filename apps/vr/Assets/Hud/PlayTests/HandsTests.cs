using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Hud.PlayTests
{
    /// <summary>The tracked hands: their restyle, their short pointer stub and a picture of them.</summary>
    public sealed class HandsTests
    {
        static readonly string[] Visuals = { "LeftHandQuestVisual", "RightHandQuestVisual" };

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
            HudApp.Instance.Rebuild();
            yield return null;
        }

        [Test]
        public void Hands_Are_Restyled()
        {
            var app = HudApp.Instance;
            Assert.AreEqual(2, app.Hands.Restyled);

            var copies = new List<Material>();
            foreach (string name in Visuals)
            {
                var material = HandMaterial(HandRenderer(name));
                Assert.IsNotNull(material, name + " still wears the sample's material.");
                copies.Add(material);
                AssertRgb(new Color32(0xE6, 0xE6, 0xE6, 0xFF), material.GetColor("_EdgeColor"));
                AssertRgb(new Color32(0x2B, 0x2B, 0x2B, 0xFF), material.GetColor("_MainColor"));
                Assert.AreEqual(0.6f, material.GetColor("_MainColor").a, 0.01f);
            }
            Assert.AreSame(copies[0], copies[1], "Both hands should share one copy.");

            app.Hands.Apply(Color.magenta);
            Assert.AreSame(copies[0], HandMaterial(HandRenderer(Visuals[0])), "The copy should be made only once.");
            AssertRgb(Color.magenta, copies[0].GetColor("_FingerColor_1"));
        }

        [Test]
        public void Hand_Feedback_Uses_The_Accent()
        {
            HudApp.Instance.Hands.Apply(Color.magenta);
            int fingers = 0;
            foreach (string name in Visuals)
            {
                foreach (var behaviour in HandRenderer(name).transform.parent.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour.GetType().Name != "ColorMaterialPropertyAffordanceReceiver") continue;
                    // Read by name: the affordance types are obsolete and drag in another assembly.
                    if ((string)Property(behaviour, "colorPropertyName") == "_EdgeColor") continue;
                    var theme = Property(Property(behaviour, "affordanceThemeDatum"), "Value");
                    var hovered = theme.GetType().GetMethod("GetAffordanceThemeDataForIndex").Invoke(theme, new object[] { (byte)2 });
                    AssertRgb(Color.magenta, (Color)hovered.GetType().GetField("animationStateStartValue").GetValue(hovered));
                    fingers++;
                }
            }
            Assert.Greater(fingers, 0, "No pinch feedback was found on the hands.");
        }

        [Test]
        public void Hand_Pointers_Use_The_Short_Stub()
        {
            int found = 0;
            foreach (var line in Object.FindObjectsByType<CurveVisualController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!UnderAHand(line.transform)) continue;
                Assert.AreEqual(0.15f, line.restingVisualLineLength, 0.001f, line.name);
                found++;
            }
            Assert.GreaterOrEqual(found, 2, "Each hand should have a pointer line.");
        }

        [UnityTest]
        public IEnumerator Hands_Shot()
        {
            var app = HudApp.Instance;
            var eye = app.Rig.transform;
            var view = eye.rotation * Quaternion.Euler(10f, 0f, 0f);
            var stands = new List<GameObject>();
            for (int i = 0; i < Visuals.Length; i++)
            {
                var target = eye.position + view * new Vector3(i == 0 ? -0.12f : 0.12f, 0f, 0.45f);
                // Fingers up, backs of the hands towards the wearer.
                stands.Add(StandIn(HandRenderer(Visuals[i]).transform.parent.gameObject, target,
                    view * Quaternion.LookRotation(Vector3.up, Vector3.back)));
            }
            yield return new WaitForSecondsRealtime(1.6f);

            Directory.CreateDirectory("Logs/shots");
            HudSmokeTests.Capture(app, "Logs/shots/hands.png");
            foreach (var stand in stands) Object.Destroy(stand);
        }

        /// <summary>A still copy of a hand, so that the rig and its tracking are left alone.</summary>
        static GameObject StandIn(GameObject visual, Vector3 position, Quaternion rotation)
        {
            var stand = new GameObject("Hand stand-in");
            stand.SetActive(false);
            var copy = Object.Instantiate(visual, stand.transform);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;

            for (int i = copy.transform.childCount - 1; i >= 0; i--)
            {
                var child = copy.transform.GetChild(i).gameObject;
                if (child.name.Contains("Affordances")) Object.DestroyImmediate(child);
            }
            var scripts = copy.GetComponents<MonoBehaviour>();
            for (int i = scripts.Length - 1; i >= 0; i--) Object.DestroyImmediate(scripts[i]);

            copy.SetActive(true);
            stand.transform.rotation = rotation;
            stand.SetActive(true);
            var renderer = stand.GetComponentInChildren<SkinnedMeshRenderer>();
            renderer.enabled = true;
            stand.transform.position += position - renderer.bounds.center;
            return stand;
        }

        static SkinnedMeshRenderer HandRenderer(string visual)
        {
            foreach (var renderer in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (renderer.transform.parent != null && renderer.transform.parent.name == visual) return renderer;
            Assert.Fail("No hand renderer under " + visual);
            return null;
        }

        static Material HandMaterial(Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material.name.EndsWith(" (HUD)")) return material;
            return null;
        }

        static object Property(object target, string name) { return target.GetType().GetProperty(name).GetValue(target); }

        static bool UnderAHand(Transform child)
        {
            for (var t = child; t != null; t = t.parent)
                if (t.name == "Left Hand" || t.name == "Right Hand") return true;
            return false;
        }

        static void AssertRgb(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, 0.01f);
            Assert.AreEqual(expected.g, actual.g, 0.01f);
            Assert.AreEqual(expected.b, actual.b, 0.01f);
        }
    }
}
