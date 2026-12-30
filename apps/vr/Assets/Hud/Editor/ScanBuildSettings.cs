using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace Hud.Editor
{
    /// <summary>
    /// Project settings Scan mode needs, applied from code so a scene rebuild or an APK build always
    /// has them: camera image support on the Meta camera feature (which also makes the package add
    /// the camera permissions to the manifest) and plain HTTP, for a server on the owner's network.
    /// </summary>
    public static class ScanBuildSettings
    {
        public static void Apply()
        {
            EnableCameraImages();
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            AssetDatabase.SaveAssets();
        }

        static void EnableCameraImages()
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            // Full name: the Android XR package has a class of the same name.
            var feature = settings == null
                ? null
                : settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARCameraFeature>();
            if (feature == null)
            {
                Debug.LogError("[HUD] The Meta camera feature is missing from the Android OpenXR settings; Scan mode will have no camera.");
                return;
            }
            if (!feature.enabled)
                Debug.LogError("[HUD] The Meta camera feature is disabled in the Android OpenXR settings; Scan mode will have no camera.");

            feature.cameraImageSupportEnabled = true;
            EditorUtility.SetDirty(feature);
        }
    }
}
