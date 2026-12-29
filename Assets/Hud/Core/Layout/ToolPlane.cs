using System;

namespace Hud.Core
{
    /// <summary>What the camera sees: field of view, and its tilt from the head (right and up positive).</summary>
    public struct CameraView
    {
        public float HorizontalFov, VerticalFov, YawDegrees, PitchDegrees;

        public CameraView(float horizontalFov, float verticalFov, float yawDegrees = 0f, float pitchDegrees = 0f)
        {
            HorizontalFov = horizontalFov; VerticalFov = verticalFov;
            YawDegrees = yawDegrees; PitchDegrees = pitchDegrees;
        }

        public bool IsValid
        {
            get { return HorizontalFov > 1f && HorizontalFov < 170f && VerticalFov > 1f && VerticalFov < 170f; }
        }
    }

    /// <summary>
    /// Maps between camera image points and the flat, head-locked tool canvas, which faces the centre
    /// section one rig unit away. Canvas positions are in canvas units from its centre, +y up. The
    /// camera's offset from the eyes is ignored, so near objects are placed slightly off.
    /// </summary>
    public static class ToolPlane
    {
        public const float Width = 1200f, Height = 800f;

        /// <summary>The direction the canvas faces, from the horizon; up is positive.</summary>
        public static readonly float PitchDegrees = VisorSurface.CentreLinePitchDegrees
            + SectionLayout.Get(SectionId.Centre).Rect.Y / VisorSurface.UnitsPerDegree;

        /// <summary>Rays at or behind this distance along the canvas normal cannot be projected.</summary>
        private const double MinDepth = 0.05;

        private const double DegreesToRadians = Math.PI / 180.0;

        /// <summary>
        /// The image point (0..1, y down) seen at the canvas centre, which need not be the middle of
        /// the image. It is (0.5, 0.5) for an invalid view.
        /// </summary>
        public static void Aim(CameraView view, out float imageX, out float imageY)
        {
            imageX = 0.5f; imageY = 0.5f;
            if (!view.IsValid) return;

            double plane = PitchDegrees * DegreesToRadians;
            double y = Math.Sin(plane), z = Math.Cos(plane);

            // Head to camera: undo the camera's yaw, then its pitch. The canvas centre has no x.
            double yaw = view.YawDegrees * DegreesToRadians, pitch = view.PitchDegrees * DegreesToRadians;
            double x1 = -z * Math.Sin(yaw);
            double z1 = z * Math.Cos(yaw);
            double y2 = y * Math.Cos(pitch) - z1 * Math.Sin(pitch);
            double z2 = z1 * Math.Cos(pitch) + y * Math.Sin(pitch);

            imageX = (float)(0.5 + 0.5 * (x1 / z2) / HalfTangent(view.HorizontalFov));
            imageY = (float)(0.5 - 0.5 * (y2 / z2) / HalfTangent(view.VerticalFov));
        }

        /// <summary>
        /// The canvas rectangle around a detected box, clipped to the canvas. False if the view is
        /// invalid, a corner cannot be projected, or the rectangle's centre is off the canvas.
        /// </summary>
        public static bool TryPlace(Detection box, CameraView view, out FlatRect rect)
        {
            rect = default(FlatRect);
            if (!view.IsValid) return false;

            float left = float.MaxValue, right = float.MinValue;
            float bottom = float.MaxValue, top = float.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                float imageX = box.X + ((corner & 1) == 0 ? -box.Width : box.Width) / 2f;
                float imageY = box.Y + ((corner & 2) == 0 ? -box.Height : box.Height) / 2f;
                float u, v;
                if (!TryProject(imageX, imageY, view, out u, out v)) return false;
                left = Math.Min(left, u);
                right = Math.Max(right, u);
                bottom = Math.Min(bottom, v);
                top = Math.Max(top, v);
            }

            const float HalfWidth = Width / 2f, HalfHeight = Height / 2f;
            // Negated so that a NaN centre is rejected too.
            if (!(Math.Abs((left + right) / 2f) <= HalfWidth && Math.Abs((bottom + top) / 2f) <= HalfHeight))
                return false;

            left = Math.Max(left, -HalfWidth);
            right = Math.Min(right, HalfWidth);
            bottom = Math.Max(bottom, -HalfHeight);
            top = Math.Min(top, HalfHeight);
            rect = new FlatRect((left + right) / 2f, (bottom + top) / 2f, right - left, top - bottom);
            return true;
        }

        private static bool TryProject(float imageX, float imageY, CameraView view, out float u, out float v)
        {
            u = 0f; v = 0f;

            // The ray through the image point, one unit ahead of the camera.
            double x = (2.0 * imageX - 1.0) * HalfTangent(view.HorizontalFov);
            double y = (1.0 - 2.0 * imageY) * HalfTangent(view.VerticalFov);

            // Camera to head: the camera's pitch, then its yaw.
            double yaw = view.YawDegrees * DegreesToRadians, pitch = view.PitchDegrees * DegreesToRadians;
            double y1 = y * Math.Cos(pitch) + Math.Sin(pitch);
            double z1 = Math.Cos(pitch) - y * Math.Sin(pitch);
            double x2 = x * Math.Cos(yaw) + z1 * Math.Sin(yaw);
            double z2 = z1 * Math.Cos(yaw) - x * Math.Sin(yaw);

            // Head to canvas.
            double plane = PitchDegrees * DegreesToRadians;
            double depth = z2 * Math.Cos(plane) + y1 * Math.Sin(plane);
            if (!(depth > MinDepth)) return false;
            u = (float)(VisorSurface.UnitsPerMetre * x2 / depth);
            v = (float)(VisorSurface.UnitsPerMetre * (y1 * Math.Cos(plane) - z2 * Math.Sin(plane)) / depth);
            return true;
        }

        private static double HalfTangent(float fovDegrees)
        {
            return Math.Tan(fovDegrees * DegreesToRadians / 2.0);
        }
    }
}
