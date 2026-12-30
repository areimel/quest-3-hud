using UnityEngine;
using UnityEngine.XR;

namespace Hud
{
    /// <summary>Head direction as stable yaw and pitch angles, and whether tracking has started.</summary>
    public static class HeadPose
    {
        /// <summary>
        /// Compass-style yaw in degrees (clockwise from above). Unlike eulerAngles.y this stays steady
        /// when the wearer looks steeply down with a tilted head.
        /// </summary>
        public static float Yaw(Transform head)
        {
            Vector3 forward = head.forward, up = head.up;
            Vector3 flat = forward - up * forward.y;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f) flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 1e-6f) return head.eulerAngles.y;
            float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            return yaw < 0f ? yaw + 360f : yaw;
        }

        /// <summary>Degrees above the horizon; negative looks down.</summary>
        public static float Pitch(Transform head)
        {
            return Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// True once the headset reports a real position and rotation. With no headset at all (the
        /// editor and tests) there is nothing to wait for, so this is true straight away.
        /// </summary>
        public static bool IsTracked()
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!device.isValid) return !Application.isMobilePlatform;
            InputTrackingState state;
            const InputTrackingState needed = InputTrackingState.Position | InputTrackingState.Rotation;
            return device.TryGetFeatureValue(CommonUsages.trackingState, out state) && (state & needed) == needed;
        }
    }
}
