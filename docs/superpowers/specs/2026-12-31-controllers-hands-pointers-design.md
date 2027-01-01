# Controllers, hands and pointers: design

Date: 2026-12-31. Status: approved by the owner (Meta model files accepted, git-ignored; dot anywhere on the glass; own Haptics toggle). Scope: `apps/vr` only.
Research behind it: `reports/Quest controller hand pointer visuals.md` (local, not committed; see Constraints).

## Intent

The owner wants the headset app to feel like Meta's own apps when holding controllers or using hands:

- controller models that show the real button labels, move with the buttons, and show which controls the thumbs and fingers rest on;
- better hand models;
- pointer rays that show where they land. Today the ray fades out after a short distance and nothing marks the hit, so it is hard to tell what a press will do.

The aim is better menus and tools for the wearer, not a new input system.

## What exists today

- The rig is Unity's Mixed Reality template prefab, unpacked into `Assets/Scenes/Hud.unity` by `Editor/HudSceneBuilder.cs`. It uses OpenXR, XR Interaction Toolkit 3.5.1 and XR Hands 1.8.1. No Meta package is installed.
- Each hand has a Near-Far Interactor whose line is drawn by `CurveVisualController`. Its UI-hit, hover and press colour gradients all end at alpha 0, the line bends, the idle line is 0.25 m, and no cursor exists. That is the whole cause of the pointing complaint.
- `Runtime/Visor/VisorRaycaster.cs` already reports the hit point on the bent glass.
- Controllers are the template's generic `UniversalController.fbx`, with no labels.
- Hands are XRI's `LeftHandQuestVisual` / `RightHandQuestVisual` with the `Unity_Hand` shader. Hand tracking, the Meta aim pose and the input modality manager are already enabled, so pinch on the HUD may already work (unverified on the headset).
- `HudInput` binds shortcuts to controllers only.

## Goals

1. The wearer can always see where each pointer lands on the HUD and whether a press is registering.
2. Controllers look like the real Touch Plus controllers, labels included, with moving buttons, triggers and sticks, and a visible mark on each control that is being touched.
3. Hands look close to Meta's default grey hands and point at the HUD with the same cursor.
4. Menus and tools give hover and press feedback (highlight and haptics).
5. 72 Hz is held on the headset.

## Non-goals

- Installing Meta XR Core SDK or Interaction SDK as packages; switching to Meta's OVR rig.
- Hands drawn wrapped around a held controller (needs XR Hands 1.9; a later branch).
- The headset's runtime hand mesh (needs Unity OpenXR 1.18; a later branch).
- A palm gesture for edit mode or any hand-only shortcut. Hands can point and pinch; shortcuts stay on the controllers.
- New sounds. The gamedev skill bans generated sounds and there is no recorded click in the project.

## Anti-goals

- Meta's model or texture files appearing in git history. The repository is public and MIT-licensed; Meta's SDK licence does not allow its materials under open-source terms.
- A cursor that is smoothed separately from the hit test, so it shows a different place from where the press goes.
- A fresh clone that cannot build because the Meta files are missing.

## Constraints

- Linux editor in batch mode, one Unity process at a time. Meta ships no Linux editor build of its native plugin.
- Project rules: the HUD is built from code; colours and timings come from `ThemeTokens`; logic goes in `Hud.Core` with tests; files under about 300 to 400 lines; no new package without need; no new shader keywords.
- The research notes and report paraphrase some Meta pages marked signed-in or draft. `research_notes/` and `reports/` stay untracked.
- Claude cannot see inside the headset. Every on-headset result needs the owner's eyes.

## Approaches

**A. Add Meta's SDK packages on the current rig.** Interaction SDK Essentials gives Meta's hands but no controller model (its prefab holds a placeholder). The controller models are in Core SDK: 321 MB unpacked, switches on its own OpenXR feature set, removes other OpenXR loaders from the build, no Linux editor plugin, and its controller components need `OVRManager`. High risk for two model files.

**B. No Meta files at all.** Load the headset's own controller model at run time through `XR_FB_render_model`. Needs a custom OpenXR feature, glTF and KTX2 loader packages, and our own button animation. The one public example got the model loading but not the animation. Clean on licence, most code, all debugged on the device.

**B+. No Meta package, but Meta's Touch Plus model files (chosen, pending approval).** A script downloads the Core SDK archive from Meta's public registry and copies out only the two Touch Plus models, their textures, animator controllers and clips into a git-ignored folder. Our own small component drives the animator from Input System actions. The files are used under Meta's SDK licence, inside the app, on Meta hardware. Least code, least risk; costs a licence acceptance by the owner and a fallback path.

**C. Meta's OVR rig.** Rewrites the rig, `VisorRaycaster` and input. Rejected.

The pointer and hand work is the same under every approach and needs no Meta file.

## Design

### 1. Pointer (first, no dependency)

New folder `Assets/Hud/Runtime/Pointer/`, new Core file `Core/Pointer/PointerMath.cs`.

- **Ray over the HUD:** straight, about 3 mm tapering to 2 mm, alpha rising to about 0.8 and staying there to the hit. Colour is the theme accent.
- **Where the dot shows (my call):** anywhere the ray meets the visor glass inside the HUD's area, not only over buttons. Today only buttons and dialog plates give a hit, so a dot tied to hits alone would vanish between controls. Over a control the dot comes from the interactor's own end point; elsewhere on the glass it comes from the same surface formula (`VisorSurface.Raycast`), drawn fainter, so the wearer can see their aim on the way to a button. Hover states and the sway hold still follow real hits only. On the flat tool panels the dot follows real hits.
- **Ray off the HUD:** a faint stub, 0.2 m, so the wearer can find their aim. This keeps PRD 6.6 ("the ray appears only when pointed at a widget") in spirit; the PRD line is reworded to say so.
- **Cursor:** a dot with a thin dark outline at the hit, 0.7 degrees across (about 12 mm at 1 m) whatever the distance, lying on the glass, drawn over the HUD. It shrinks to 83% and takes the accent tint while pressed; with a hand it shrinks with pinch strength. It reads the same end point the interactor uses (`TryGetCurveEndPoint` / `TryGetCurveEndNormal`), with no smoothing of its own.
- **Haptics:** a light tick when the ray enters a selectable control, a firmer pulse on press. Controllers only. They follow a new **Haptics** toggle on the settings page that holds Effects, on by default (my call). The toggle is headset-only, like **Use phone location**: it is not synced and changes nothing in `packages/schema` or the wire contract.
- **Parts:** `PointerMath` (cursor size from head distance, press scale, stub and line alpha; plain C#, tested), `PointerCursor` (one per interactor, both hands and both controllers share it), `PointerStyle` (writes the line settings and colours from `ThemeTokens` into `CurveVisualController`), `PointerHaptics`. `HudApp` owns a `HudPointers` object that finds the interactors after scene load and restyles them in `Rebuild`, so a theme change recolours the ray. Nothing is added to the scene by hand.

### 2. Controllers

- `tools/fetch-meta-controllers.sh` downloads Core SDK 210.0.0 from `npm.developer.oculus.com`, checks its hash, and copies only the Touch Plus FBX, textures, animator controllers and clips, with their `.meta` files, into `Assets/ThirdParty/MetaTouchPlus/` (git-ignored). It prints the licence address and asks for a yes before downloading. A notice file `Assets/Hud/Licenses/META-SDK-NOTICE.md` is committed.
- The models load at run time, not through the scene (my call): the fetched files sit in a `Resources` folder inside the ignored directory, and a small `ControllerModels` component on the rig swaps the template model for the Meta one when `Resources.Load` finds it, and logs which is in use. The committed `Hud.unity` is the same for everyone and holds no reference to a file a fresh clone lacks, so fresh clones and CI still build, with the template controllers.
- A URP material of our own references Meta's textures (the shipped material targets another shader).
- `Runtime/Controllers/ControllerVisual.cs`, one component used for both hands, feeds the animator's seven floats (`Button 1`, `Button 2`, `Button 3`, `Trigger`, `Grip`, `Joy X`, `Joy Y`) from Input System actions.
- **Touch marks:** a small soft glow in the theme accent on the bone of each control that reports touch: A/B or X/Y, thumbstick, thumbrest, trigger. Which marks are lit is decided by `Core/Controllers/ControllerTouchState.cs` (tested). The Quest reports touch per control, not finger position, so this is "which button", not a moving fingertip.
- **Alignment:** start from the derived offset (+60 degrees about X, position 0, -0.020, 0.046 under the grip pose) and tune with the owner in the headset. The offset lives in one constant.
  - **Correction (2027-01-01):** the rig's Left and Right Controller objects follow the OpenXR aim pose, not the grip pose, and Meta's offset was measured from the grip. So the controller models and the stick-menu ring sat about 60 degrees and some centimetres off. Fixed with a `ControllerGrip` component that keeps an object at the grip pose under each controller visual; `ControllerModels` and `RadialMenuView` hang from it. The pointer still uses aim. Still needs confirming on the headset.

### 3. Hands

- A tuned copy of the `Unity_Hand` material under `Assets/Hud`: two dark greys by view angle, light outline, wrist fade, fingertip glow on pinch. No new shader unless the copy cannot do the wrist fade.
- Hands use the same `PointerCursor`; the stub is 0.15 m; the ray hides while that hand is poking.
- Confirm on the headset that pinch presses HUD buttons; fix the rig setup in `HudSceneBuilder` if it does not.
- PRD section 10 item 3 is split: "pinch to interact" moves into the product, "palm gesture for edit mode" stays later.

### 4. Menus and tools pass

Using the gamedev loop and Meta's design review skill on the PlayMode pictures:

- every pressable control shows a hover state and a pressed state under the ray (check `Ui` button factory once, not per widget);
- Meta's guidance is targets of at least 2.5 degrees (about 44 mm at 1 m) with 12 mm spacing. Our `ControlHeight` defaults to 30 and list rows are 24. This is not made a hard rule here (my call): it would rework every theme and widget minimum size. The pass reports the measured sizes and changes theme metrics only where the owner finds a control hard to hit in the headset;
- fix only faults the pictures or the owner show.

### 5. Proof

- New PlayMode shots: `pointer-hit.png`, `pointer-edge.png`, `pointer-press.png`, `pointer-idle.png`, `controllers.png`, `hands.png`, compared with the saved before-pictures.
- EditMode tests for `PointerMath` and `ControllerTouchState`.
- Frame time on the headset over Wi-Fi adb, before and after, against 13.9 ms.
- A checklist for the owner: ray reaches the button, dot sits on the glass at the edges, dot shrinks on press, tick on hover, labels readable, buttons move, touch marks light, controller sits in the hand correctly, hands look right, pinch presses.

### 6. Documents

PRD 6.6 and section 10, `apps/vr/CLAUDE.md` (architecture lines, the fetch script, the fallback), `.gitignore`, the notice file.

## Order of work

1. Pointer and haptics. 2. Menus pass. 3. Hands. 4. Controllers (after the owner accepts the licence point). 5. Proof and documents. Each lands as its own commit.

## Left to the builder

- Exact line widths, alphas, glow size and haptic strengths: start from the values above and tune from pictures and the owner's feedback.
- Whether the cursor is a quad with a small unlit shader or a sprite on an overlay canvas, as long as it draws over the HUD and adds no shader keyword.
- How the touch glow is drawn (small quad per bone or emission), as long as Meta's files are not modified.

## Open for the owner

1. Accept using Meta's model files under Meta's SDK licence, kept out of git (approach B+)? If not, controllers fall back to approach B (more work, no button animation at first) or stay generic.
2. Haptics as its own settings toggle (my call above), or tied to Effects?
