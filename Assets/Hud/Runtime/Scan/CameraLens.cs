using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>A pinhole camera and where it sits on the head.</summary>
    public struct CameraLens
    {
        /// <summary>Focal length as a fraction of the image's width and height.</summary>
        public Vector2 Focal;

        /// <summary>Principal point, 0..1 in the image, y down.</summary>
        public Vector2 Centre;

        public Pose HeadFromCamera;

        /// <summary>The direction from the camera through an image point (0..1, y down), in head space.</summary>
        public Vector3 HeadDirection(float x, float y)
        {
            var ray = new Vector3((x - Centre.x) / Focal.x, (Centre.y - y) / Focal.y, 1f);
            return (HeadFromCamera.rotation * ray).normalized;
        }

        /// <summary>
        /// Field of view and tilt. Yaw and pitch are those of the image's centre pixel, so an off-centre
        /// lens is folded in. Roll is lost.
        /// </summary>
        public CameraView View
        {
            get
            {
                Vector3 middle = HeadDirection(0.5f, 0.5f);
                return new CameraView(
                    2f * Mathf.Atan(0.5f / Focal.x) * Mathf.Rad2Deg,
                    2f * Mathf.Atan(0.5f / Focal.y) * Mathf.Rad2Deg,
                    Mathf.Atan2(middle.x, middle.z) * Mathf.Rad2Deg,
                    Mathf.Asin(Mathf.Clamp(middle.y, -1f, 1f)) * Mathf.Rad2Deg);
            }
        }

        /// <summary>
        /// A lens from intrinsics in pixels, for an image of the given size. A size other than the
        /// calibrated one is taken to be a centred crop of it, scaled to the same width.
        /// </summary>
        public static CameraLens From(Vector2 focalPx, Vector2 centrePx, Vector2Int calibrated, int width, int height, Pose pose)
        {
            float scale = (float)width / calibrated.x;
            float cropY = (calibrated.y * scale - height) / 2f;
            return new CameraLens
            {
                Focal = new Vector2(focalPx.x * scale / width, focalPx.y * scale / height),
                Centre = new Vector2(centrePx.x * scale / width, (centrePx.y * scale - cropY) / height),
                HeadFromCamera = pose
            };
        }
    }
}
