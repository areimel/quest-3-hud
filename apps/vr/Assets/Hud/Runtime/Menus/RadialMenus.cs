using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace Hud
{
    /// <summary>
    /// The thumbstick menus: tilting a stick opens a ring of modes or profiles over that controller, and
    /// letting go picks the slot pointed at. <see cref="RadialMenuState"/> decides, a
    /// <see cref="RadialMenuView"/> draws.
    /// </summary>
    public sealed class RadialMenus : IDisposable
    {
        static readonly MenuSlot[] NoSlots = new MenuSlot[0];

        sealed class Side
        {
            public bool Left;
            public readonly RadialMenuState State = new RadialMenuState();
            public RadialMenuView View;
            /// <summary>What the open ring was opened as.</summary>
            public StickMenu Menu;
            public IReadOnlyList<MenuSlot> Slots = NoSlots;
            public Vector2 Stick;

            public string Name { get { return Left ? "left" : "right"; } }
        }

        readonly HudApp app;
        readonly Side leftSide, rightSide;

        public RadialMenus(HudApp app)
        {
            this.app = app;
            leftSide = new Side { Left = true, View = new RadialMenuView(true) };
            rightSide = new Side { Left = false, View = new RadialMenuView(false) };
            app.Rebuilt += OnRebuilt;
        }

        public bool IsOpen(bool left) { return Of(left).State.IsOpen; }

        /// <summary>The slot pointed at, or -1 while shut.</summary>
        public int Pointed(bool left) { return Of(left).State.Pointed; }

        /// <summary>The slots of an open menu; empty while it is shut.</summary>
        public IReadOnlyList<MenuSlot> Slots(bool left) { return Of(left).Slots; }

        public RadialMenuView View(bool left) { return Of(left).View; }

        /// <summary>Reads both sticks. Call once a frame.</summary>
        public void Tick()
        {
            Feed(true, app.Input.LeftStick);
            Feed(false, app.Input.RightStick);
        }

        /// <summary>One frame of one stick. <see cref="Tick"/> and the scene tests come through here.</summary>
        public void Feed(bool left, Vector2 stick)
        {
            var side = Of(left);
            var settings = app.State.Menus;
            var menu = left ? settings.Left : settings.Right;
            bool allowed = menu != StickMenu.Off && !app.Alerts.IsAlerting
                && (menu != StickMenu.Modes || !app.Edit.IsActive);
            // A ring whose stick was given another menu shuts without a pick.
            if (side.State.IsOpen && menu != side.Menu) allowed = false;

            // Nothing is built for a resting stick: this runs every frame.
            if (!side.State.IsOpen
                && (!allowed || stick.sqrMagnitude < RadialMenuMath.OpenAt * RadialMenuMath.OpenAt)) return;

            if (!side.State.IsOpen) side.Menu = menu;
            side.Stick = stick;
            var slots = Build(side.Menu);
            var step = side.State.Update(stick.x, stick.y, slots.Count, allowed);

            if (step.Opened) app.Events.Publish(new MenuOpened(side.Name, MenuName(side.Menu)));
            if (side.State.IsOpen)
            {
                side.Slots = slots;
                if (step.PointedChanged) Pulse(side, PointerMath.HoverHapticAmplitude, PointerMath.HoverHapticSeconds);
                Draw(side);
                return;
            }
            if (!step.Closed) return;
            side.Slots = NoSlots;
            side.View.Hide();
            // Last: a new profile rebuilds the app, so this ring must already be shut.
            if (step.Picked >= 0) Pick(side, slots[step.Picked]);
        }

        public void Dispose()
        {
            app.Rebuilt -= OnRebuilt;
            leftSide.View.Dispose();
            rightSide.View.Dispose();
        }

        Side Of(bool left) { return left ? leftSide : rightSide; }

        static string MenuName(StickMenu menu) { return menu == StickMenu.Modes ? "modes" : "profiles"; }

        List<MenuSlot> Build(StickMenu menu)
        {
            if (menu == StickMenu.Modes)
                return MenuSlots.Modes(app.Modes.Ids, app.Modes.Names, app.Modes.Current.Id);

            var ids = app.Profiles.Ids;
            var names = new string[ids.Count];
            for (int i = 0; i < names.Length; i++) names[i] = app.Profiles.Get(ids[i]).Name;
            return MenuSlots.Profiles(ids, names, app.Active.Id);
        }

        void Draw(Side side)
        {
            side.View.Show(app.FlatUi, side.Slots, side.State.Pointed, side.Stick);
        }

        /// <summary>A rebuild replaces the UI kit, so an open ring is drawn again in the new look.</summary>
        void OnRebuilt()
        {
            Redraw(leftSide);
            Redraw(rightSide);
        }

        void Redraw(Side side)
        {
            if (!side.State.IsOpen) return;
            side.Slots = Build(side.Menu);
            // The list may have shrunk; the next update settles where the stick points.
            Draw(side);
        }

        void Pick(Side side, MenuSlot slot)
        {
            bool changed = slot.Enabled && !slot.Current;
            app.Events.Publish(new MenuPicked(side.Name, MenuName(side.Menu), slot.Id, changed));
            if (!changed) return;
            Pulse(side, PointerMath.PressHapticAmplitude, PointerMath.PressHapticSeconds);
            if (side.Menu == StickMenu.Modes) app.Modes.Set(slot.Id);
            else app.SwitchProfile(slot.Id);
        }

        /// <summary>The player is on the controller, above its visual. Without one there is no pulse.</summary>
        void Pulse(Side side, float amplitude, float seconds)
        {
            if (!app.State.HapticsEnabled) return;
            var visual = side.View.Visual;
            if (visual == null) return;
            var player = visual.GetComponentInParent<HapticImpulsePlayer>(true);
            if (player != null) player.SendHapticImpulse(amplitude, seconds);
        }
    }
}
