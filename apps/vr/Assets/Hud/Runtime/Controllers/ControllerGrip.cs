using UnityEngine;
using UnityEngine.InputSystem;

namespace Hud
{
    /// <summary>
    /// Keeps its object at a controller's OpenXR grip pose, which is where the controller itself is.
    /// The rig's controller objects follow the aim pose, which suits the pointer but is turned about
    /// 60 degrees from the grip and a few centimetres away. Without a tracked controller it rests on
    /// the rig's controller object.
    /// </summary>
    public sealed class ControllerGrip : MonoBehaviour
    {
        const int PositionAndRotation = 3;

        Transform controller;
        InputAction position, rotation, tracking;

        /// <summary>
        /// Makes a grip object under a controller visual, so that it is switched on and off with it.
        /// Free it with <see cref="Remove"/>.
        /// </summary>
        public static ControllerGrip Create(Transform visual, bool left, string name)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(visual, false);
            // The template turns and mirrors its visual. This undoes that, so that nothing on the grip
            // is mirrored.
            var scale = visual.localScale;
            var unturn = Quaternion.Inverse(visual.localRotation);
            var unscale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            holder.localScale = unscale;
            holder.localRotation = unturn;
            holder.localPosition = Vector3.Scale(unscale, unturn * -visual.localPosition);

            var grip = new GameObject("Grip pose").AddComponent<ControllerGrip>();
            grip.transform.SetParent(holder, false);
            grip.controller = visual.parent;
            string hand = "<XRController>" + (left ? "{LeftHand}" : "{RightHand}") + "/";
            grip.position = Bind(hand + "devicePosition", "Vector3");
            grip.rotation = Bind(hand + "deviceRotation", "Quaternion");
            grip.tracking = Bind(hand + "trackingState", "Integer");
            grip.Follow();
            return grip;
        }

        /// <summary>
        /// Called by the owner as well as on destroy, because an object that was never active gets no
        /// OnDestroy.
        /// </summary>
        public void Remove()
        {
            Release();
            // Null when a scene load has already destroyed it.
            if (this != null) Destroy(transform.parent.gameObject);
        }

        static InputAction Bind(string path, string type)
        {
            var action = new InputAction(type: InputActionType.Value, binding: path, expectedControlType: type);
            action.Enable();
            return action;
        }

        void Release()
        {
            if (position == null) return;
            position.Dispose();
            rotation.Dispose();
            tracking.Dispose();
            position = rotation = tracking = null;
        }

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }
        void OnDestroy() { Release(); }

        void LateUpdate() { Follow(); }

        // After the rig's own pose drivers have taken the newest poses.
        [BeforeRenderOrder(90)]
        void OnBeforeRender() { Follow(); }

        void Follow()
        {
            if (position == null || controller == null || controller.parent == null) return;
            // Losing tracking keeps the last place on the controller, as the rig's pose driver does.
            if ((tracking.ReadValue<int>() & PositionAndRotation) != PositionAndRotation) return;
            var space = controller.parent;
            // Relative to the controller, because the holder above this undoes the visual's mirroring.
            transform.localPosition = controller.InverseTransformPoint(space.TransformPoint(position.ReadValue<Vector3>()));
            transform.localRotation = Quaternion.Inverse(controller.rotation) * space.rotation * rotation.ReadValue<Quaternion>();
        }
    }
}
