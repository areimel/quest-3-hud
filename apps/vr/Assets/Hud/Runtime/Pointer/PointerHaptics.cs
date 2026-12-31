using System;
using Hud.Core;
using UnityEngine;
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
        Component hovered;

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
            // A plate or a disabled button takes the ray but does nothing: no pulse for those.
            if (interactor.uiPressInput.ReadWasPerformedThisFrame() && Control(result.gameObject) != null && enabled())
                player.SendHapticImpulse(PointerMath.PressHapticAmplitude, PointerMath.PressHapticSeconds);
        }

        public void Dispose()
        {
            if (player != null && interactor != null) interactor.uiHoverEntered.RemoveListener(OnHover);
        }

        void OnHover(UIHoverEventArgs args)
        {
            var over = Control(args.uiObject);
            // One tick a control: the ray also "enters" each child graphic of the same button.
            if (over != null && over != hovered && enabled())
                player.SendHapticImpulse(PointerMath.HoverHapticAmplitude, PointerMath.HoverHapticSeconds);
            hovered = over;
        }

        /// <summary>The thing under the ray that a press would act on: a usable button, or a slider.</summary>
        static Component Control(GameObject under)
        {
            if (under == null) return null;
            var selectable = under.GetComponentInParent<Selectable>();
            if (selectable != null) return selectable.IsInteractable() ? selectable : null;
            return under.GetComponentInParent<HudSlider>();
        }
    }
}
