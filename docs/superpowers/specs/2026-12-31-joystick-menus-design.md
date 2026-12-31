# Joystick menus: design

Date: 2026-12-31. Status: approved by the owner as a plan; details below are the builder's calls unless marked **owner**.

## Intent

Switching visor mode or profile today means pressing a button until the right one comes round. The owner wants a ring of choices on each controller, driven by its thumbstick, in the manner of the weapon wheel in Space Pirate Trainer: tilt toward a slot, and with practice it becomes a flick that needs no look.

- **owner** Left stick: Standard, Scan, Tracking (the Highlight mode), and two greyed slots, Thermal and Night vision, marked coming soon.
- **owner** Right stick: the HUD's profiles.
- **owner** Which menu sits on which stick can be changed.

## Goals, non-goals

- Goals: one flick to any mode or profile; readable at arm's length; nothing on the visor itself; the lists come from the mode host and the profile store, never from a second list.
- Non-goals: building Highlight, Thermal or Night vision; syncing the menu setting to the companion; menus for hands; editing individual slots.
- Would be a failure: a menu that opens by accident while the thumb rests on the stick, or one that switches something the wearer did not point at.

## Approaches

1. **Ring on the controller, pick on release** (chosen). The ring floats above the stick and turns to face the wearer. Tilting opens it, the slot in the stick's direction lights, letting go picks. Closest to the reference, and the eye is already near the hand.
2. Ring in the centre of the visor. Easier to read, but the centre belongs to alerts and settings, and it covers the room.
3. Tilt to point, click the stick to confirm. Safer against slips, but both stick clicks already mean something (next profile, recentre) and a click moves the stick.

## Behaviour

- A menu opens when its stick passes 0.55 of full tilt and closes below 0.30. On closing, the slot last pointed at is picked. Below 0.45 the pointed slot no longer changes, so the wobble of a stick springing back cannot move the pick.
- Slot 0 is at the top (stick forward); the rest go clockwise in equal wedges. A pointed slot keeps the stick for 8 degrees past its edge, so the light does not flicker on a border.
- Picking the current choice, or a slot that is greyed, does nothing. That is also how to cancel.
- A light haptic tick when the pointed slot changes and a firmer one on a pick that changes something, both under the existing Haptics setting.
- Both menus are shut during an alert. The mode menu is also shut in edit mode, as the Y button is.
- Mode slots are fixed: standard, scan, highlight (shown as "Tracking"), thermal, night vision. A mode slot is live only when the mode host has a mode with that id, so Tracking is greyed until Highlight mode is registered and then works with no change here. Thermal and Night vision carry a small "Soon" tag.
- Profile slots are the store's profiles in its order, at most 8.
- The stick clicks and the Y button keep their present meaning.
- The template rig's stick locomotion (move, turn, teleport) is removed from the scene, and the stick actions on each controller's input manager are cleared: the HUD never used them, and the template's teleport mode hides the pointer when a stick is tilted forward.

## Look

A world-space canvas, child of the controller's visual, about 6 cm above the stick, turned each frame to face the head. Built with `HudApp.FlatUi` and theme colours only. The ring sits on the themed dialog plate, because it floats in front of both the room and the widgets and greyed labels are lost without one. Labels at `TextStyle.Small`, scaled so they look the same size at 0.45 m as visor text does at 1 m. Pointed slot: `LiveColor`. Current choice: accent with a small mark. Greyed: `Muted` at reduced alpha. A short tick from the centre shows the stick's direction.

## Setting

`AppState.Menus` (`MenuSettings`): `Left` and `Right`, each `Off`, `Modes` or `Profiles`; defaults Modes and Profiles. Headset only, never synced (like Haptics), so the contract and the protocol do not change. A "Menus" settings page, the last one, has one cycle row per stick.

## Code

`Hud.Core`, folder `Core/Menus/`, all with EditMode tests:

```csharp
public enum StickMenu { Off, Modes, Profiles }
public sealed class MenuSettings { public StickMenu Left { get; set; } = StickMenu.Modes;
                                   public StickMenu Right { get; set; } = StickMenu.Profiles;
                                   public void Normalise(); }          // unknown numbers go back to the default
public enum MenuSlotKind { Mode, Profile, ComingSoon }
public sealed class MenuSlot { public MenuSlotKind Kind; public string Id, Label; public bool Enabled, Current; }
public static class MenuSlots {
    public const int MaxSlots = 8;
    public static List<MenuSlot> Modes(IReadOnlyList<string> registeredIds, IReadOnlyList<string> registeredNames, string currentId);
    public static List<MenuSlot> Profiles(IReadOnlyList<string> ids, IReadOnlyList<string> names, string currentId);
}
public static class RadialMenuMath {
    public const float OpenAt = 0.55f, CloseAt = 0.30f, HoldDegrees = 8f;
    public static int SlotAt(float x, float y, int count, int previous);     // -1 for count 0
    public static void Direction(int index, int count, out float x, out float y);   // unit vector to a slot's middle, y up
}
public struct RadialStep { public bool Opened, Closed, PointedChanged; public int Picked; }   // Picked is -1 unless closing
public sealed class RadialMenuState {
    public bool IsOpen { get; } public int Pointed { get; }                  // -1 while shut
    public RadialStep Update(float x, float y, int count, bool allowed);     // allowed false shuts without a pick
}
```

`VisorModeIds` gains `Highlight = "highlight"`, `Thermal = "thermal"`, `NightVision = "night-vision"` (ids only; nothing is registered).

Events in `Core/Events/MenuEvents.cs`: `MenuOpened(hand, menu)` as `menu.opened`, `MenuPicked(hand, menu, id, changed)` as `menu.picked`. `hand` is `left` or `right`, `menu` is `modes` or `profiles`, `id` a mode or profile id.

Runtime, folder `Runtime/Menus/`:

- `RadialMenus` (plain class, `HudApp.Menus`): one `RadialMenuState` and one `RadialMenuView` per hand; `Tick()` reads `HudInput.LeftStick` / `RightStick`, builds the slots, publishes events, sends haptics and calls `Modes.Set(id)` or `SwitchProfile(id)`. Scene tests drive it through `Feed(bool left, Vector2 stick)`.
- `RadialMenuView` (plain class): finds the controller visual, owns the canvas, `Show(slots, pointed, stick)`, `Hide()`, `Dispose()`.
- `MenusSettingsPage`, added to `SettingsPanel`.
- `VisorModeHost` exposes `Ids` and `Names`; `ProfileStore` already lists ids.

## Checks

EditMode tests for Core. A scene test opens each menu through `Feed`, asserts a pick switches mode and profile and that greyed slots do nothing, and saves `radial-modes.png`, `radial-profiles.png` and `settings-menus.png`. Feel, reach and legibility on the headset are for the owner.
