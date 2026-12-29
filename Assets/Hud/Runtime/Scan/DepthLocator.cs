using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Hud
{
    /// <summary>
    /// Measures how far away something is by casting a ray against the headset's depth data.
    /// The ray cast manager sits disabled in the scene and is only enabled once the scene permission
    /// is held, because enabling it earlier logs errors. Answers 0 (unknown) until it is running.
    /// </summary>
    public sealed class DepthLocator
    {
        readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
        ARRaycastManager manager;
        bool searched;

        /// <summary>
        /// Call while the camera feed runs. The ray caster takes some frames to get ready, so this
        /// enables it ahead of the first distance that is asked for.
        /// </summary>
        public void Tick()
        {
            if (!searched)
            {
                searched = true;
                manager = Object.FindAnyObjectByType<ARRaycastManager>(FindObjectsInactive.Include);
            }
            if (manager != null && !manager.enabled && ScanPermissions.Has(ScanPermissions.Scene)) manager.enabled = true;
        }

        public void Stop()
        {
            if (manager != null) manager.enabled = false;
        }

        /// <summary>Metres from the head to the first surface along the ray, or 0 if unknown.</summary>
        public float Distance(Ray worldRay, Vector3 head)
        {
            if (manager == null || !manager.enabled) return 0f;
            if (manager.subsystem == null || !manager.subsystem.running) return 0f;
            if (!manager.Raycast(worldRay, hits, TrackableType.Depth) || hits.Count == 0) return 0f;
            return Vector3.Distance(head, hits[0].pose.position);
        }
    }
}
