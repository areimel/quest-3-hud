using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using TouchPlus = UnityEngine.XR.OpenXR.Features.Interactions.MetaQuestTouchPlusControllerProfile.QuestTouchPlusController;

namespace Hud.PlayTests
{
    /// <summary>
    /// Which pose the controllers really follow. Simulated Touch Plus devices report a grip and an aim
    /// pose that differ, and the scene's own TrackedPoseDrivers and input actions move the rig.
    /// </summary>
    public sealed class ControllerPoseTests
    {
        const string LayoutName = "QuestTouchPlusController";
        const float MaxMillimetres = 1f, MaxDegrees = 0.5f;

        // The right hand's grip in tracking space (name, position, Euler); the left hand's is the mirror
        // image. Aim sits 5 cm along its own ray, so a hand pointing away from the origin has |aim| >
        // |grip|, and one pointing back towards it has |grip| > |aim|.
        static readonly (string Name, Vector3 Position, Vector3 Euler)[] Placements =
        {
            ("front", new Vector3(0.15f, -0.25f, 0.35f), new Vector3(-60f, 0f, 0f)),
            ("right", new Vector3(0.45f, -0.10f, 0.15f), new Vector3(-60f, -90f, 20f)),
            ("far", new Vector3(0.10f, 0.05f, 0.70f), new Vector3(-60f, 0f, -30f)),
            ("near", new Vector3(0.05f, -0.15f, 0.20f), new Vector3(-60f, 180f, 0f)),
            ("left", new Vector3(-0.45f, -0.10f, 0.15f), new Vector3(-60f, -90f, 0f)),
            ("turned", new Vector3(0.25f, -0.35f, 0.30f), new Vector3(-20f, 140f, 75f))
        };

        sealed class Hand
        {
            public string Name;
            public TouchPlus Device;
            public Transform Visual, Controller, Space;
            public Pose Grip, Aim;
        }

        readonly List<Hand> hands = new List<Hand>();
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorBehaviour;
        bool settingsChanged, registered, menusChanged;
        StickMenu leftMenu, rightMenu;

        static bool FilesPresent =>
            Resources.Load<GameObject>(ControllerModels.DefaultFolder + "/MetaQuestTouchPlus_Left") != null;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // No headset is attached in a test run, so XR start-up messages are expected.
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Hud", LoadSceneMode.Single);
            yield return null;
            yield return null;

            // A test run has no focused Game view, which must not hold the events back.
            var settings = InputSystem.settings;
            background = settings.backgroundBehavior;
            editorBehaviour = settings.editorInputBehaviorInPlayMode;
            settingsChanged = true;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // OpenXR only registers its layouts when it is set up for the editor's build target.
            registered = InputSystem.LoadLayout(LayoutName) == null;
            if (registered) InputSystem.RegisterLayout<TouchPlus>(LayoutName);
            // It would switch the controllers on and off by what XR reports.
            var modality = Object.FindAnyObjectByType<XRInputModalityManager>(FindObjectsInactive.Include);
            if (modality != null) modality.enabled = false;

            hands.Clear();
            hands.Add(Connect("Left", CommonUsages.LeftHand));
            hands.Add(Connect("Right", CommonUsages.RightHand));
            yield return null;
            yield return Move(Placements[0]);
            LogAssert.ignoreFailingMessages = false;
        }

        [TearDown]
        public void Restore()
        {
            var app = HudApp.Instance;
            if (menusChanged)
            {
                // Off shuts an open ring without a pick.
                app.State.Menus.Left = app.State.Menus.Right = StickMenu.Off;
                app.Menus.Feed(true, Vector2.zero);
                app.Menus.Feed(false, Vector2.zero);
                app.State.Menus.Left = leftMenu;
                app.State.Menus.Right = rightMenu;
                app.MarkStateDirty();
            }
            app.enabled = true;
            foreach (var hand in hands)
                if (hand.Device != null && hand.Device.added) InputSystem.RemoveDevice(hand.Device);
            if (registered) InputSystem.RemoveLayout(LayoutName);
            if (!settingsChanged) return;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorBehaviour;
        }

        [UnityTest]
        public IEnumerator Models_Follow_The_Grip_Pose()
        {
            if (!FilesPresent) Assert.Ignore("Meta's controller files have not been fetched.");
            var errors = new List<string>();
            foreach (var placement in Placements)
            {
                yield return Move(placement);
                foreach (var hand in hands)
                {
                    var visual = hand.Visual.GetComponentInChildren<ControllerVisual>(true);
                    Assert.IsNotNull(visual, hand.Name);
                    string what = placement.Name + " " + hand.Name;
                    var position = hand.Grip.position + hand.Grip.rotation * new Vector3(0f, -0.020f, 0.046f);
                    Check(errors, what, visual.transform.parent, hand.Space.TransformPoint(position),
                        hand.Space.rotation * hand.Grip.rotation * Quaternion.Euler(60f, 0f, 0f));
                    if (hand.Name == "Right" && visual.transform.localToWorldMatrix.determinant <= 0f)
                        errors.Add(what + ": the model is mirrored");
                }
            }
            Assert.IsEmpty(errors, "Models off the grip pose:\n" + string.Join("\n", errors));
        }

        [UnityTest]
        public IEnumerator Pointers_Follow_The_Aim_Pose()
        {
            var report = new List<string>();
            bool wrong = false;
            foreach (var placement in Placements)
            {
                yield return Move(placement);
                foreach (var hand in hands)
                {
                    var at = hand.Controller.localPosition;
                    var turn = hand.Controller.localRotation;
                    string position = Near(at, hand.Aim.position) ? "aim" : Near(at, hand.Grip.position) ? "grip" : "neither";
                    string rotation = Near(turn, hand.Aim.rotation) ? "aim" : Near(turn, hand.Grip.rotation) ? "grip" : "neither";
                    wrong |= position != "aim" || rotation != "aim";
                    string longer = hand.Grip.position.magnitude > hand.Aim.position.magnitude ? "grip" : "aim";
                    report.Add($"{placement.Name} {hand.Name}: position {position}, rotation {rotation} (|{longer}| larger)");
                }
            }
            foreach (var hand in hands)
            {
                var driver = hand.Controller.GetComponent<TrackedPoseDriver>();
                report.Add($"{hand.Name} actions read {driver.positionInput.action.activeControl?.path} and "
                    + driver.rotationInput.action.activeControl?.path);
            }
            Assert.IsFalse(wrong, "Controllers off the aim pose:\n" + string.Join("\n", report));
        }

        [UnityTest]
        public IEnumerator Ring_Anchor_Follows_The_Grip_Pose()
        {
            var app = HudApp.Instance;
            // Its own reading of the resting sticks would let go of the rings.
            app.enabled = false;
            leftMenu = app.State.Menus.Left;
            rightMenu = app.State.Menus.Right;
            menusChanged = true;
            app.State.Menus.Left = StickMenu.Modes;
            app.State.Menus.Right = StickMenu.Profiles;
            app.Menus.Feed(true, Vector2.up);
            app.Menus.Feed(false, Vector2.up);

            var errors = new List<string>();
            foreach (var placement in Placements)
            {
                yield return Move(placement);
                foreach (var hand in hands)
                {
                    var anchor = hand.Visual.Find("Stick menu anchor/Grip pose");
                    Assert.IsNotNull(anchor, hand.Name + " has no ring anchor.");
                    Check(errors, placement.Name + " " + hand.Name, anchor,
                        hand.Space.TransformPoint(hand.Grip.position), hand.Space.rotation * hand.Grip.rotation);
                }
            }
            Assert.IsEmpty(errors, "Ring anchors off the grip pose:\n" + string.Join("\n", errors));
        }

        [UnityTest]
        public IEnumerator Model_Keeps_Its_Place_When_Tracking_Is_Lost()
        {
            if (!FilesPresent) Assert.Ignore("Meta's controller files have not been fetched.");
            var right = hands[1];
            var model = right.Visual.GetComponentInChildren<ControllerVisual>(true).transform;
            var position = model.position;
            right.Grip = new Pose(Vector3.zero, Quaternion.identity);
            right.Aim = right.Grip;
            Send(right, 0);
            yield return null;
            yield return null;
            Assert.IsTrue(Near(model.position, position), "An untracked reading moved the model.");
        }

        [UnityTest]
        public IEnumerator Pose_Shot()
        {
            if (!FilesPresent) Assert.Ignore("Meta's controller files have not been fetched.");
            var space = hands[1].Space;
            var position = space.TransformPoint(hands[1].Grip.position);
            var marker = Marker(position, space.rotation * hands[1].Grip.rotation);
            yield return null;
            Directory.CreateDirectory("Logs/shots");
            Picture("Logs/shots/controller-align-side.png", position, -space.right, space.up);
            Picture("Logs/shots/controller-align-top.png", position, -space.up, space.forward);
            foreach (var renderer in marker.GetComponentsInChildren<Renderer>()) Object.Destroy(renderer.sharedMaterial);
            Object.Destroy(marker);
        }

        // ---- The devices -----------------------------------------------------------------

        static Hand Connect(string side, UnityEngine.InputSystem.Utilities.InternedString usage)
        {
            var hand = new Hand { Name = side, Device = InputSystem.AddDevice<TouchPlus>() };
            InputSystem.SetDeviceUsage(hand.Device, usage);
            foreach (var candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (candidate.name == side + " Controller Visual") hand.Visual = candidate;
            Assert.IsNotNull(hand.Visual, "No " + side + " controller visual.");
            hand.Controller = hand.Visual.parent;
            hand.Space = hand.Controller.parent;
            for (var t = hand.Visual; t != null; t = t.parent) t.gameObject.SetActive(true);
            var driver = hand.Controller.GetComponent<TrackedPoseDriver>();
            Assert.IsTrue(driver != null && driver.enabled, side + " controller has no working TrackedPoseDriver.");
            return hand;
        }

        IEnumerator Move((string Name, Vector3 Position, Vector3 Euler) placement)
        {
            foreach (var hand in hands)
            {
                var position = placement.Position;
                var euler = placement.Euler;
                if (hand.Name == "Left")
                {
                    position.x = -position.x;
                    euler = new Vector3(euler.x, -euler.y, -euler.z);
                }
                hand.Grip = new Pose(position, Quaternion.Euler(euler));
                var aim = hand.Grip.rotation * Quaternion.Euler(60f, 0f, 0f);
                hand.Aim = new Pose(position + aim * new Vector3(0f, 0f, 0.05f), aim);
                Send(hand);
            }
            // One frame for the input update, which moves the drivers, and one to settle.
            yield return null;
            yield return null;
            // The test's own footing: without this a failure below would say nothing.
            foreach (var hand in hands)
            {
                Assert.IsTrue(Near(hand.Device.devicePosition.ReadValue(), hand.Grip.position), "Grip was not received.");
                Assert.IsTrue(Near(hand.Device.pointerPosition.ReadValue(), hand.Aim.position), "Aim was not received.");
            }
        }

        // Only the top-level controls: the layout puts devicePose and pointer both at offset 0, over each
        // other and over these, so writing into either would spoil the rest.
        static void Send(Hand hand, int tracking = 3)
        {
            var device = hand.Device;
            InputEventPtr state;
            using (StateEvent.From(device, out state))
            {
                device.isTracked.WriteValueIntoEvent(tracking == 0 ? 0f : 1f, state);
                device.trackingState.WriteValueIntoEvent(tracking, state);
                device.devicePosition.WriteValueIntoEvent(hand.Grip.position, state);
                device.deviceRotation.WriteValueIntoEvent(hand.Grip.rotation, state);
                device.pointerPosition.WriteValueIntoEvent(hand.Aim.position, state);
                device.pointerRotation.WriteValueIntoEvent(hand.Aim.rotation, state);
                InputSystem.QueueEvent(state);
            }
        }

        // ---- Checks and pictures ---------------------------------------------------------

        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) * 1000f <= MaxMillimetres;

        static bool Near(Quaternion a, Quaternion b) => Quaternion.Angle(a, b) <= MaxDegrees;

        static void Check(List<string> errors, string what, Transform actual, Vector3 position, Quaternion rotation)
        {
            if (Near(actual.position, position) && Near(actual.rotation, rotation)) return;
            errors.Add($"{what}: {Vector3.Distance(actual.position, position) * 1000f:F1} mm, "
                + $"{Quaternion.Angle(actual.rotation, rotation):F1} degrees");
        }

        /// <summary>A white ball at the pose with its X, Y and Z axes in red, green and blue, drawn over everything.</summary>
        static GameObject Marker(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Grip marker");
            root.transform.SetPositionAndRotation(position, rotation);
            foreach (var axis in new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward })
            {
                bool middle = axis == Vector3.zero;
                var part = GameObject.CreatePrimitive(middle ? PrimitiveType.Sphere : PrimitiveType.Cube);
                Object.Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = axis * 0.03f;
                part.transform.localScale = middle ? Vector3.one * 0.008f : Vector3.one * 0.0015f + axis * 0.06f;
                var material = new Material(Shader.Find("Hidden/Internal-Colored")) { renderQueue = 4000 };
                material.color = middle ? Color.white : new Color(axis.x, axis.y, axis.z);
                material.SetInt("_ZTest", (int)CompareFunction.Always);
                part.GetComponent<Renderer>().sharedMaterial = material;
            }
            return root;
        }

        /// <summary>An orthographic picture, 25 cm across, looking at a point along a direction.</summary>
        static void Picture(string path, Vector3 target, Vector3 direction, Vector3 up)
        {
            var camera = new GameObject("Shot camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 0.125f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.42f, 0.40f, 0.37f, 1f);
            // Near enough that the other hand and the visor stay out of the picture.
            camera.farClipPlane = 0.55f;
            camera.nearClipPlane = 0.05f;
            camera.cullingMask = ~LayerMask.GetMask("XR Simulation");
            camera.transform.SetPositionAndRotation(target - direction * 0.35f, Quaternion.LookRotation(direction, up));

            var texture = new RenderTexture(1200, 1200, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = texture;
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = texture;
            var image = new Texture2D(1200, 1200, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1200, 1200), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());

            camera.targetTexture = null;
            Object.Destroy(image);
            Object.Destroy(texture);
            Object.Destroy(camera.gameObject);
        }
    }
}
