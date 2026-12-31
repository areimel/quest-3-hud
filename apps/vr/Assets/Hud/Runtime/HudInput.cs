using System;
using Hud.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hud
{
    /// <summary>The controller shortcuts that work anywhere in the HUD (PRD section 6.6).</summary>
    public sealed class HudInput : IDisposable
    {
        readonly HudEvents events;
        readonly InputAction editMode, nextProfile, recentre, nextMode, scan;
        readonly InputAction leftStick, rightStick;
        readonly InputAction devBudget, devMark;     // null outside development builds

        public event Action EditModePressed;
        public event Action NextProfilePressed;
        public event Action RecentrePressed;
        public event Action NextModePressed;
        /// <summary>Steps the detector's work limit. Never raised outside development builds.</summary>
        public event Action DevBudgetPressed;
        /// <summary>Marks a moment in the log. Never raised outside development builds.</summary>
        public event Action DevMarkPressed;

        /// <summary>Whether the scan trigger is down now.</summary>
        public bool ScanHeld { get { return scan.IsPressed(); } }

        /// <summary>Where the left thumbstick is now, each axis from -1 to 1. The stick menus read these.</summary>
        public Vector2 LeftStick { get { return leftStick.ReadValue<Vector2>(); } }
        public Vector2 RightStick { get { return rightStick.ReadValue<Vector2>(); } }

        /// <param name="events">Told of each press; null tells nobody.</param>
        public HudInput(HudEvents events = null)
        {
            this.events = events;
            // Keyboard bindings are for trying the HUD in the editor without a headset.
            editMode = Create("<XRController>{LeftHand}/menu", "<Keyboard>/e", "edit", () => EditModePressed);
            nextProfile = Create("<XRController>{LeftHand}/{Primary2DAxisClick}", "<Keyboard>/p", "profile", () => NextProfilePressed);
            recentre = Create("<XRController>{RightHand}/{Primary2DAxisClick}", "<Keyboard>/r", "recentre", () => RecentrePressed);
            nextMode = Create("<XRController>{LeftHand}/{SecondaryButton}", "<Keyboard>/m", "mode", () => NextModePressed);
            scan = Create("<XRController>{RightHand}/{TriggerButton}", "<Keyboard>/space");
            leftStick = CreateStick("<XRController>{LeftHand}/{Primary2DAxis}");
            rightStick = CreateStick("<XRController>{RightHand}/{Primary2DAxis}");
            if (Debug.isDebugBuild)
            {
                devBudget = Create("<XRController>{LeftHand}/{PrimaryButton}", "<Keyboard>/b", "budget", () => DevBudgetPressed);
                // On the right hand: every left-hand button and stick click already does something.
                devMark = Create("<XRController>{RightHand}/{SecondaryButton}", "<Keyboard>/k", "mark", () => DevMarkPressed);
            }
        }

        /// <param name="controllerPath">Null for a shortcut with no controller button.</param>
        /// <param name="button">The name a press is published under.</param>
        InputAction Create(string controllerPath, string keyboardPath, string button = null, Func<Action> handler = null)
        {
            var action = new InputAction(type: InputActionType.Button);
            if (controllerPath != null) action.AddBinding(controllerPath);
            action.AddBinding(keyboardPath);
            if (handler != null)
                action.performed += _ =>
                {
                    events?.Publish(new ButtonPressed(button));
                    var h = handler();
                    if (h != null) h();
                };
            action.Enable();
            return action;
        }

        /// <summary>A stick has no keyboard stand-in: scene tests feed the menus directly.</summary>
        static InputAction CreateStick(string controllerPath)
        {
            var action = new InputAction(type: InputActionType.Value, expectedControlType: "Vector2");
            action.AddBinding(controllerPath);
            action.Enable();
            return action;
        }

        public void Dispose()
        {
            leftStick.Dispose();
            rightStick.Dispose();
            editMode.Dispose();
            nextProfile.Dispose();
            recentre.Dispose();
            nextMode.Dispose();
            scan.Dispose();
            if (devBudget != null) devBudget.Dispose();
            if (devMark != null) devMark.Dispose();
        }
    }
}
