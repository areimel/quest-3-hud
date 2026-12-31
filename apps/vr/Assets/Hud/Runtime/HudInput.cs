using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hud
{
    /// <summary>The controller shortcuts that work anywhere in the HUD (PRD section 6.6).</summary>
    public sealed class HudInput : IDisposable
    {
        readonly InputAction editMode, nextProfile, recentre, nextMode, scan;
        readonly InputAction devBudget;     // null outside development builds

        public event Action EditModePressed;
        public event Action NextProfilePressed;
        public event Action RecentrePressed;
        public event Action NextModePressed;
        /// <summary>Steps the detector's work limit. Never raised outside development builds.</summary>
        public event Action DevBudgetPressed;

        /// <summary>Whether the scan trigger is down now.</summary>
        public bool ScanHeld { get { return scan.IsPressed(); } }

        public HudInput()
        {
            // Keyboard bindings are for trying the HUD in the editor without a headset.
            editMode = Create("<XRController>{LeftHand}/menu", "<Keyboard>/e", () => EditModePressed);
            nextProfile = Create("<XRController>{LeftHand}/{Primary2DAxisClick}", "<Keyboard>/p", () => NextProfilePressed);
            recentre = Create("<XRController>{RightHand}/{Primary2DAxisClick}", "<Keyboard>/r", () => RecentrePressed);
            nextMode = Create("<XRController>{LeftHand}/{SecondaryButton}", "<Keyboard>/m", () => NextModePressed);
            scan = Create("<XRController>{RightHand}/{TriggerButton}", "<Keyboard>/space");
            if (Debug.isDebugBuild)
                devBudget = Create("<XRController>{LeftHand}/{PrimaryButton}", "<Keyboard>/b", () => DevBudgetPressed);
        }

        static InputAction Create(string controllerPath, string keyboardPath, Func<Action> handler = null)
        {
            var action = new InputAction(type: InputActionType.Button);
            action.AddBinding(controllerPath);
            action.AddBinding(keyboardPath);
            if (handler != null) action.performed += _ => { var h = handler(); if (h != null) h(); };
            action.Enable();
            return action;
        }

        public void Dispose()
        {
            editMode.Dispose();
            nextProfile.Dispose();
            recentre.Dispose();
            nextMode.Dispose();
            scan.Dispose();
            if (devBudget != null) devBudget.Dispose();
        }
    }
}
