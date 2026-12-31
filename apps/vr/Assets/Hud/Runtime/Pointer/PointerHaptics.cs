using System;
using Hud.Core;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Hud
{
    /// <summary>
    /// A light tick as a controller's ray enters a control and a firmer pulse as it presses. A hand has
    /// no haptic player, so for one this does nothing.
    /// </summary>
    public sealed class PointerHaptics : IDisposable
    {
        readonly NearFarInteractor interactor;
        readonly Func<bool> enabled;
        readonly HapticImpulsePlayer player;
        Selectable hovered;

        public PointerHaptics(NearFarInteractor interactor, Func<bool> enabled)
        {
            this.interactor = interactor;
            this.enabled = enabled;
            player = interactor.GetComponentInParent<HapticImpulsePlayer>(true);
            if (player != null) interactor.uiHoverEntered.AddListener(OnHover);
        }

        /// <summary>Watches for the press, and for the ray leaving the HUD. Call once a frame.</summary>
        public void Tick()
        {
            if (player == null || interactor == null) return;
            RaycastResult result;
            if (!interactor.isActiveAndEnabled || !interactor.TryGetCurrentUIRaycastResult(out result))
            {
                hovered = null;
                return;
            }
            if (interactor.uiPressInput.ReadWasPerformedThisFrame() && enabled())
                player.SendHapticImpulse(PointerMath.PressHapticAmplitude, PointerMath.PressHapticSeconds);
        }

        public void Dispose()
        {
            if (player != null && interactor != null) interactor.uiHoverEntered.RemoveListener(OnHover);
        }

        void OnHover(UIHoverEventArgs args)
        {
            var over = args.uiObject != null ? args.uiObject.GetComponentInParent<Selectable>() : null;
            if (over != null && !over.IsInteractable()) over = null;
            // One tick a control: the ray also "enters" each child graphic of the same button.
            if (over != null && over != hovered && enabled())
                player.SendHapticImpulse(PointerMath.HoverHapticAmplitude, PointerMath.HoverHapticSeconds);
            hovered = over;
        }
    }
}
