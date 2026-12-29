#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Hud
{
    /// <summary>The runtime permissions a scan needs. Outside a headset none is held and none is asked for.</summary>
    public static class ScanPermissions
    {
        public const string Camera = "horizonos.permission.HEADSET_CAMERA";
        public const string Scene = "com.oculus.permission.USE_SCENE";

#if UNITY_ANDROID && !UNITY_EDITOR
        static volatile bool asking;
        static volatile bool answered;

        public static bool Has(string permission) { return Permission.HasUserAuthorizedPermission(permission); }

        /// <summary>The camera request has a reply.</summary>
        public static bool Answered { get { return answered || Has(Camera); } }

        /// <summary>Asks for whatever is missing, unless a request is still open.</summary>
        public static void RequestAll()
        {
            if (asking) return;
            var missing = new System.Collections.Generic.List<string>();
            if (!Has(Camera)) missing.Add(Camera);
            if (!Has(Scene)) missing.Add(Scene);
            if (missing.Count == 0) return;

            asking = true;
            if (missing.Contains(Camera)) answered = false;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += Reply;
            callbacks.PermissionDenied += Reply;
            callbacks.PermissionRequestDismissed += Reply;
            Permission.RequestUserPermissions(missing.ToArray(), callbacks);
        }

        static void Reply(string permission)
        {
            if (permission == Camera) answered = true;
            // Open until the scene permission, asked second, is answered or already held.
            if (permission == Scene || Has(Scene)) asking = false;
        }
#else
        public static bool Has(string permission) { return false; }

        /// <summary>The camera request has a reply.</summary>
        public static bool Answered { get { return true; } }

        /// <summary>Asks for whatever is missing.</summary>
        public static void RequestAll() { }
#endif
    }
}
