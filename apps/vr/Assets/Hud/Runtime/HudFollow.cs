using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// How the visor keeps up with the head: locked with sway, rigidly locked, lazy or room-pinned.
    /// The rig calls <see cref="Step"/> once a frame and <see cref="Refresh"/> just before rendering.
    /// </summary>
    public sealed class HudFollow
    {
        const float PositionEaseSeconds = 0.12f;
        /// <summary>Longest wait for head tracking before showing the HUD anyway.</summary>
        const float TrackingWaitSeconds = 8f;

        readonly FollowState lazy = new FollowState();
        readonly SwayState sway = new SwayState();
        FollowSettings settings = new FollowSettings();
        // Kept apart from the settings, which are edited in place before they are applied again.
        FollowMode mode = new FollowSettings().Mode;
        Quaternion swayOffset = Quaternion.identity;
        Quaternion previousHead;
        bool hasPreviousHead;
        float placeAskedAt;

        /// <summary>False until the HUD has been put in front of a tracked head.</summary>
        public bool Placed { get; private set; }

        /// <summary>Edit mode: lazy and locked HUDs stop in the room; a swaying one only stops swaying.</summary>
        public bool Frozen { get; set; }

        /// <summary>Keeps the sway offset as it is, so a control does not drift from under the ray.</summary>
        public bool HoldSway { get; set; }

        /// <summary>Off makes sway a rigid lock, whatever its strength.</summary>
        public bool SwayEnabled { get; set; } = true;

        /// <summary>Takes new settings. The HUD is only re-centred if the follow mode changed.</summary>
        public void Apply(FollowSettings follow)
        {
            settings = follow;
            if (follow.Mode == mode) return;
            mode = follow.Mode;
            Recentre();
        }

        /// <summary>Puts the HUD directly in front of the wearer at the next step.</summary>
        public void Recentre()
        {
            Placed = false;
            placeAskedAt = Time.realtimeSinceStartup;
            lazy.Initialised = false;
            ResetSway();
        }

        public void ResetSway()
        {
            sway.Reset();
            swayOffset = Quaternion.identity;
            hasPreviousHead = false;
        }

        public void Step(Transform body, Transform head, float deltaTime)
        {
            if (!Placed)
            {
                // Wait until the headset reports a real pose, or the HUD would be placed at the rig
                // origin (possibly on the floor) and a room-pinned profile would stay there.
                if (!HeadPose.IsTracked() && Time.realtimeSinceStartup - placeAskedAt < TrackingWaitSeconds) return;
                Place(body, head);
                return;
            }

            if (mode == FollowMode.Sway) StepSway(head.rotation, deltaTime);
            else if (mode == FollowMode.Lazy && !Frozen) StepLazy(body, head, deltaTime);
            Refresh(body, head);
        }

        /// <summary>
        /// Re-applies the head-locked modes to the latest head pose. The pose is refreshed once more
        /// just before rendering, and a HUD that missed it would visibly shimmer against the view.
        /// </summary>
        public void Refresh(Transform body, Transform head)
        {
            if (!Placed) return;
            if (mode == FollowMode.Sway)
                body.SetPositionAndRotation(head.position, head.rotation * swayOffset);
            else if (mode == FollowMode.Locked && !Frozen)
                body.SetPositionAndRotation(head.position, head.rotation);
        }

        void Place(Transform body, Transform head)
        {
            FollowMath.Snap(lazy, HeadPose.Yaw(head), mode == FollowMode.Lazy ? HeadPose.Pitch(head) : 0f);
            bool headLocked = mode == FollowMode.Locked || mode == FollowMode.Sway;
            body.SetPositionAndRotation(head.position, headLocked ? head.rotation : LazyRotation());
            Placed = true;
        }

        void StepLazy(Transform body, Transform head, float deltaTime)
        {
            FollowMath.StepLazyYaw(lazy, HeadPose.Yaw(head), settings, deltaTime);
            FollowMath.StepLazyPitch(lazy, HeadPose.Pitch(head), settings, deltaTime);
            Vector3 position = Vector3.Lerp(body.position, head.position, FollowMath.EaseFraction(PositionEaseSeconds, deltaTime));
            body.SetPositionAndRotation(position, LazyRotation());
        }

        void StepSway(Quaternion head, float deltaTime)
        {
            var from = hasPreviousHead ? previousHead : head;
            // Kept current even while held, so letting go does not look like one big head turn.
            previousHead = head;
            hasPreviousHead = true;
            if (!SwayEnabled)
            {
                // Before the hold check, so switching effects off under the ray still removes the lag.
                sway.Reset();
                swayOffset = Quaternion.identity;
                return;
            }
            if (Frozen || HoldSway)
            {
                sway.Settle();
                return;
            }

            float deltaYaw, deltaPitch, offsetYaw, offsetPitch;
            SwayMath.HeadLocalDelta(ToCore(from), ToCore(head), out deltaYaw, out deltaPitch);
            SwayMath.Step(sway, deltaYaw, deltaPitch, settings.SwayStrength, deltaTime,
                out offsetYaw, out offsetPitch);
            var offset = SwayMath.Offset(offsetYaw, offsetPitch);
            swayOffset = new Quaternion(offset.X, offset.Y, offset.Z, offset.W);
        }

        Quaternion LazyRotation() { return Quaternion.Euler(-lazy.PitchDegrees, lazy.YawDegrees, 0f); }

        static System.Numerics.Quaternion ToCore(Quaternion q) { return new System.Numerics.Quaternion(q.x, q.y, q.z, q.w); }
    }
}
