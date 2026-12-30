using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace Hud.Editor
{
    /// <summary>
    /// Generates Assets/Scenes/Hud.unity from the Mixed Reality template's rig prefab, with the
    /// template's demo behaviour (spawning, plane detection, occlusion, tutorial) removed. The scene
    /// is generated rather than hand-edited so it can be recreated from the command line:
    ///   unity run . -- -executeMethod Hud.Editor.HudSceneBuilder.Build
    /// The HUD itself is not in the scene; HudBootstrap creates it at startup.
    /// </summary>
    public static class HudSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Hud.unity";
        const string RigPrefab = "Assets/MRTemplateAssets/Prefabs/MR Interaction Setup.prefab";

        /// <summary>Demo objects in the template rig that the HUD does not want.</summary>
        static readonly string[] RemoveObjects = { "Goal Manager", "Object Spawner", "Contact Spawn Trigger" };

        /// <summary>Components to switch off: environment sensing the HUD does not use.</summary>
        static readonly string[] DisableComponents =
        {
            "ARPlaneManager", "ARBoundingBoxManager", "ARFaceManager", "ARAnchorManager",
            "AROcclusionManager", "ARShaderOcclusion", "ARFeatureController", "OcclusionManager"
        };

        [MenuItem("HUD/Rebuild Scene")]
        public static void Build()
        {
            ScanBuildSettings.Apply();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefab);
            if (prefab == null) throw new InvalidOperationException("Rig prefab not found at " + RigPrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "XR Rig";

            var doomed = new List<GameObject>();
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (Array.IndexOf(RemoveObjects, t.name) >= 0) doomed.Add(t.gameObject);
            foreach (var go in doomed) UnityEngine.Object.DestroyImmediate(go);

            foreach (var behaviour in rig.GetComponentsInChildren<Behaviour>(true))
                if (Array.IndexOf(DisableComponents, behaviour.GetType().Name) >= 0) behaviour.enabled = false;

            // Depth ray casts for Scan mode. It stays off until DepthLocator has the scene permission.
            var origin = rig.GetComponentInChildren<XROrigin>(true);
            if (origin == null) throw new InvalidOperationException("No XROrigin in " + RigPrefab);
            var raycasts = origin.GetComponent<ARRaycastManager>();
            if (raycasts == null) raycasts = origin.gameObject.AddComponent<ARRaycastManager>();
            raycasts.enabled = false;

            // Passthrough needs the camera to clear to fully transparent black.
            var camera = rig.GetComponentInChildren<Camera>(true);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            if (camera.GetComponent<ARCameraManager>() == null) camera.gameObject.AddComponent<ARCameraManager>();

            // A soft light so the controller models are visible; the HUD itself is unlit.
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.6f, 0.6f, 0.6f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[HUD] Scene rebuilt at " + ScenePath);
        }
    }
}
