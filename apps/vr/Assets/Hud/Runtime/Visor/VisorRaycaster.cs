using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Hud
{
    /// <summary>
    /// Makes the controller ray hit HUD elements where they are drawn. UGUI only knows the flat layout,
    /// so this finds where the ray meets the curved glass, asks the stock ray-caster what lies at the
    /// matching flat point, and reports the hit back on the glass so the visible ray ends there.
    /// </summary>
    /// <remarks>
    /// Poking with a finger or controller tip is ignored on the bent HUD: it would act on the flat
    /// layout, which can be centimetres behind what is drawn.
    /// A drag within an element needs the same treatment: <see cref="HudSlider"/> takes its position
    /// through <see cref="ToFlatWorld"/>. A stock slider or scroll view would not work here.
    /// </remarks>
    public sealed class VisorRaycaster : TrackedDeviceGraphicRaycaster
    {
        /// <summary>Half the length, in metres, of the short probe pushed through the flat canvas.</summary>
        const float ProbeHalfLength = 0.01f;

        static readonly List<Vector3> Probe = new List<Vector3>(2);

        public static Matrix4x4 WorldToSurface { get; private set; } = Matrix4x4.identity;
        public static Matrix4x4 SurfaceToWorld { get; private set; } = Matrix4x4.identity;
        /// <summary>0 means the HUD is drawn flat, so the stock ray-cast is already right.</summary>
        public static float Radius { get; private set; }

        /// <summary>Set by the rig together with the shader globals, so hits always match the picture.</summary>
        public static void SetSurface(Matrix4x4 worldToSurface, Matrix4x4 surfaceToWorld, float radius)
        {
            WorldToSurface = worldToSurface;
            SurfaceToWorld = surfaceToWorld;
            Radius = radius;
        }

        /// <summary>
        /// Where a point reported on the curved glass lies on the flat layout, in the world. Returns
        /// the point unchanged while the HUD is drawn flat.
        /// </summary>
        public static Vector3 ToFlatWorld(Vector3 world)
        {
            if (Radius <= 0f) return world;
            float u, v, depth;
            VisorSurface.Unbend(ToCore(WorldToSurface.MultiplyPoint3x4(world)), Radius, out u, out v, out depth);
            return SurfaceToWorld.MultiplyPoint3x4(
                new Vector3(u / VisorSurface.UnitsPerMetre, v / VisorSurface.UnitsPerMetre, depth));
        }

        /// <summary>The part of the glass the sections cover, kept so the cursor allocates nothing each frame.</summary>
        static readonly FlatRect GlassArea = SectionLayout.Bounds(SectionFlow.Gap);

        /// <summary>
        /// Where a world ray meets the visor glass inside the HUD's area, whatever is drawn there. The
        /// normal points to the wearer's side. False while the HUD is drawn flat.
        /// </summary>
        public static bool TryGlassHit(Vector3 origin, Vector3 direction, out Vector3 worldPosition, out Vector3 worldNormal)
        {
            worldPosition = worldNormal = Vector3.zero;
            if (Radius <= 0f) return false;

            Vector3 from = WorldToSurface.MultiplyPoint3x4(origin);
            Vector3 along = WorldToSurface.MultiplyVector(direction);
            FlatRect area = GlassArea;
            float scale = LayoutScale();
            // As for a button: a hand held low can reach the HUD only on the ray's way out of the glass.
            for (int pass = 0; pass < 2; pass++)
            {
                float u, v, distance;
                if (!VisorSurface.Raycast(ToCore(from), ToCore(along), 0f, Radius, pass == 1, out u, out v, out distance)) continue;
                if (Mathf.Abs(u - area.X * scale) > area.Width * 0.5f * scale
                    || Mathf.Abs(v - area.Y * scale) > area.Height * 0.5f * scale) continue;

                Vector3 bent = from + along.normalized * distance;
                worldPosition = SurfaceToWorld.MultiplyPoint3x4(bent);
                worldNormal = SurfaceToWorld.MultiplyVector(new Vector3(0f, 0f, -Radius) - bent).normalized;
                return true;
            }
            return false;
        }

        static float maxScale = 1f, maxScaleRadius;

        /// <summary>The size the sections are laid out at: the profile's setting, held back as the rig does.</summary>
        static float LayoutScale()
        {
            var app = HudApp.Instance;
            if (app == null || app.Active == null) return 1f;
            if (maxScaleRadius != Radius)
            {
                maxScaleRadius = Radius;
                maxScale = SectionLayout.MaxScale(Radius);
            }
            return Mathf.Min(app.Active.Follow.Scale, maxScale);
        }

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
            var tracked = eventData as TrackedDeviceEventData;
            if (tracked == null || tracked.rayPoints == null || Radius <= 0f)
            {
                base.Raycast(eventData, resultAppendList);
                return;
            }
            if (IsPoke(tracked)) return;

            var rayPoints = tracked.rayPoints;
            float travelled = 0f;    // a curved ray has several segments; distance runs along all of them
            for (int i = 1; i < rayPoints.Count; i++)
            {
                Vector3 from = rayPoints[i - 1], to = rayPoints[i];
                if (RaycastSegment(tracked, from, to, false, travelled, resultAppendList)
                    || RaycastSegment(tracked, from, to, true, travelled, resultAppendList))
                {
                    tracked.rayHitIndex = i;
                    LastHitFrame = Time.frameCount;
                    return;
                }
                travelled += Vector3.Distance(from, to);
            }
        }

        /// <summary>The frame a controller ray last landed on the visor, so the rig can hold sway still under it.</summary>
        public static int LastHitFrame = -1;

        static bool IsPoke(TrackedDeviceEventData eventData)
        {
            var interactor = eventData.interactor;
            TrackedDeviceModel model;
            return interactor != null && interactor.TryGetUIModel(out model)
                && model.interactionType == UIInteractionType.Poke;
        }

        /// <param name="second">Try where the ray meets the glass a second time (see <see cref="VisorSurface.Raycast(System.Numerics.Vector3, System.Numerics.Vector3, float, float, bool, out float, out float, out float)"/>).</param>
        bool RaycastSegment(TrackedDeviceEventData eventData, Vector3 from, Vector3 to, bool second, float travelled,
            List<RaycastResult> results)
        {
            float depth = WorldToSurface.MultiplyPoint3x4(transform.position).z;
            Vector3 origin = WorldToSurface.MultiplyPoint3x4(from);
            Vector3 segment = WorldToSurface.MultiplyPoint3x4(to) - origin;
            float u, v, distance;
            if (!VisorSurface.Raycast(ToCore(origin), ToCore(segment), depth, Radius, second, out u, out v, out distance)) return false;
            if (distance > segment.magnitude) return false;

            var flat = new Vector3(u / VisorSurface.UnitsPerMetre, v / VisorSurface.UnitsPerMetre, depth);
            int firstNew = results.Count;
            CastProbe(eventData, SurfaceToWorld.MultiplyPoint3x4(flat), results);
            if (results.Count == firstNew) return false;

            Vector3 bent = origin + segment.normalized * distance;
            Vector3 worldPosition = SurfaceToWorld.MultiplyPoint3x4(bent);
            Vector3 towardsCentre = new Vector3(0f, 0f, -Radius) - bent;
            Vector3 worldNormal = SurfaceToWorld.MultiplyVector(towardsCentre).normalized;
            float worldDistance = travelled + Vector3.Distance(from, worldPosition);
            var viewer = eventCamera;
            for (int i = firstNew; i < results.Count; i++)
            {
                var result = results[i];
                result.worldPosition = worldPosition;
                result.worldNormal = worldNormal;
                result.distance = worldDistance;
                if (viewer != null) result.screenPosition = viewer.WorldToScreenPoint(worldPosition);
                results[i] = result;
            }
            return true;
        }

        /// <summary>Runs the stock ray-cast straight through one point of the flat canvas.</summary>
        void CastProbe(TrackedDeviceEventData eventData, Vector3 flatWorldPoint, List<RaycastResult> results)
        {
            Vector3 offset = transform.forward * ProbeHalfLength;
            Probe.Clear();
            Probe.Add(flatWorldPoint - offset);
            Probe.Add(flatWorldPoint + offset);

            var rayPoints = eventData.rayPoints;
            int rayHitIndex = eventData.rayHitIndex;
            eventData.rayPoints = Probe;
            try
            {
                base.Raycast(eventData, results);
            }
            finally
            {
                eventData.rayPoints = rayPoints;
                eventData.rayHitIndex = rayHitIndex;
            }
        }

        static System.Numerics.Vector3 ToCore(Vector3 v) { return new System.Numerics.Vector3(v.x, v.y, v.z); }
    }
}
