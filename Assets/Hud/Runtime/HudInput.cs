using System;
using UnityEngine.InputSystem;

namespace Hud
{
    /// <summary>The controller shortcuts that work anywhere in the HUD (PRD section 6.6).</summary>
    public sealed class HudInput : IDisposable
    {
        readonly InputAction editMode, nextProfile, recentre;

        public event Action EditModePressed;
        public event Action NextProfilePressed;
        public event Action RecentrePressed;

        public HudInput()
        {
            // Keyboard bindings are for trying the HUD in the editor without a headset.
            editMode = Create("<XRController>{LeftHand}/menu", "<Keyboard>/e", () => EditModePressed);
            nextProfile = Create("<XRController>{LeftHand}/{Primary2DAxisClick}", "<Keyboard>/p", () => NextProfilePressed);
            recentre = Create("<XRController>{RightHand}/{Primary2DAxisClick}", "<Keyboard>/r", () => RecentrePressed);
        }

        static InputAction Create(string controllerPath, string keyboardPath, Func<Action> handler)
        {
            var action = new InputAction(type: InputActionType.Button);
            action.AddBinding(controllerPath);
            action.AddBinding(keyboardPath);
            action.performed += _ => { var h = handler(); if (h != null) h(); };
            action.Enable();
            return action;
        }

        public void Dispose()
        {
            editMode.Dispose();
            nextProfile.Dispose();
            recentre.Dispose();
        }
    }
}
