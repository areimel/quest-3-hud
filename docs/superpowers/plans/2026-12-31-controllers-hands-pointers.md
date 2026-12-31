# Controllers, Hands and Pointers Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The wearer can always see where each pointer lands on the HUD, holds controllers that look and move like real Touch Plus controllers, and sees hands close to Meta's grey hands.

**Architecture:** Keep the XRI rig in `Hud.unity` untouched. `HudApp` owns three small runtime objects (`HudPointers`, `HudHands`, `ControllerModels`) that find the rig's interactors, hand visuals and controller visuals after scene load and restyle or replace them from code. Sizes and state logic live in `Hud.Core` with EditMode tests. Meta's model files load at run time from a git-ignored `Resources` folder, with the template model as the fallback.

**Tech Stack:** Unity 6000.3.31f1, C# 9, URP, XR Interaction Toolkit 3.5.1 (`NearFarInteractor`, `CurveVisualController`), XR Hands 1.8.1, Input System 1.20, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-31-controllers-hands-pointers-design.md`. Research: `reports/Quest controller hand pointer visuals.md` and `research_notes/Quest controller hand pointer visuals/` (local, untracked).

## Global Constraints

- All paths below are under `apps/vr/`. Read `apps/vr/CLAUDE.md` first; its rules win.
- Only the coordinator runs Unity (`tools/test.sh`, `tools/build.sh`), `pnpm` or anything on the headset. Workers write code and tests and do not run them.
- C# 9 only. One MonoBehaviour per file, named after its class. Files under about 300 lines.
- No new package, no new shader keyword, no post-processing. Nothing added to `Hud.unity` by hand; do not edit `Assets/Scenes/Hud.unity`.
- Colours come from the active theme (`ThemeTokens.Accent` through `Ui`); no hard-coded colour except the cursor's dark outline (black at 0.6 alpha).
- Meta's files are never committed: `Assets/ThirdParty/` is git-ignored. Do not modify Meta's files.
- `HudApp.Ui` and `HudApp.FlatUi` are replaced on every rebuild; never cache them.
- Never smooth the cursor separately from the interactor's end point.
- Do not put `research_notes/` or `reports/` in a commit.
- Commit subjects: `[vr-controller-and-hand-ui-improvements] type(vr): summary`, with a 1 to 4 line body. Stage files by name, each new `.cs` with its `.meta` once Unity has made it.

## Review Focus

1. A controller is put down or tracking is lost while its cursor shows: the dot and ray hide within a frame, not freeze in place. (Task 2: `Cursor_Hides_When_Interactor_Is_Disabled`.)
2. The HUD is drawn flat (`VisorRaycaster.Radius == 0`, a shader failed to load): the glass-hit fallback returns false and the dot still follows real hits. (Task 2: `GlassHit_Is_False_When_Flat`.)
3. The Meta model files are missing (fresh clone): no exception, the template controller stays, one log line. (Task 6: `Models_Fall_Back_When_Files_Are_Missing`.)
4. `HudApp.Rebuild()` runs while a ray is on a button (a slider commit, a theme change): pointers restyle and the dot stays; no stale reference to a destroyed canvas. (Task 2: `Pointers_Survive_Rebuild`.)
5. Head very close to or far from the hit (0.3 m, 3 m), or a NaN distance: cursor size stays within its clamp. (Task 1: `CursorDiameter_Is_Clamped`.)

---

## File Structure

```
Assets/Hud/Core/Pointer/PointerMath.cs              sizes, press scale, alphas (plain C#)
Assets/Hud/Core/Controllers/ControllerTouchState.cs which touch marks are lit, animator values
Assets/Hud/Runtime/Pointer/HudPointers.cs           finds interactors, owns style, cursors, haptics
Assets/Hud/Runtime/Pointer/PointerStyle.cs          writes line settings into CurveVisualController
Assets/Hud/Runtime/Pointer/PointerCursor.cs         MonoBehaviour: the landing dot for one interactor
Assets/Hud/Runtime/Pointer/PointerHaptics.cs        hover tick and press pulse
Assets/Hud/Runtime/Hands/HudHands.cs                restyles the hand materials
Assets/Hud/Runtime/Controllers/ControllerModels.cs  swaps in the Meta model when present
Assets/Hud/Runtime/Controllers/ControllerVisual.cs  MonoBehaviour: animator floats and touch marks
Assets/Hud/Tests/PointerMathTests.cs, ControllerTouchStateTests.cs
Assets/Hud/PlayTests/PointerTests.cs, ControllerTests.cs
tools/fetch-meta-controllers.sh
Assets/Hud/Licenses/META-SDK-NOTICE.md
```

Modified: `Runtime/HudApp.cs` (create the three objects in `Awake`, call their `Apply` in `Rebuild`, tick in `Update`), `Runtime/Visor/VisorRaycaster.cs` (one static method), `Core/State/AppState.cs`, `Runtime/EffectsSettingsPage.cs`, repo `.gitignore`, `PRD.md`, `apps/vr/CLAUDE.md`.

---

### Task 1: Pointer sizes and states (`Hud.Core`)

**Files:** Create `Assets/Hud/Core/Pointer/PointerMath.cs`; Test `Assets/Hud/Tests/PointerMathTests.cs`.

**Interfaces (Produces):**

```csharp
namespace Hud.Core
{
    public enum PointerTarget { None, Glass, Control }   // off the HUD, on bare glass, on something pressable
    public static class PointerMath
    {
        public const float CursorDegrees = 0.7f;
        public const float MinCursorMetres = 0.004f, MaxCursorMetres = 0.04f;
        public const float PressedScale = 0.83f;
        public const float ControllerStubMetres = 0.2f, HandStubMetres = 0.15f;
        public const float LineStartWidth = 0.003f, LineEndWidth = 0.002f;
        public const float LineAlpha = 0.8f, StubAlpha = 0.35f, GlassCursorAlpha = 0.45f;
        /// Diameter in metres of a dot CursorDegrees wide seen from eyeDistance.
        public static float CursorDiameter(float eyeDistanceMetres);
        /// 1 at rest, PressedScale fully pressed; press is clamped to 0..1.
        public static float PressScale(float press);
        /// 1 over a control, GlassCursorAlpha on bare glass, 0 for None.
        public static float CursorAlpha(PointerTarget target);
        public static float StubLength(bool hand);
    }
}
```

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void CursorDiameter_Is_About_12mm_At_1m() { Assert.AreEqual(0.0122f, PointerMath.CursorDiameter(1f), 0.0003f); }
[Test] public void CursorDiameter_Scales_With_Distance() { Assert.AreEqual(2f * PointerMath.CursorDiameter(0.8f), PointerMath.CursorDiameter(1.6f), 1e-5f); }
[Test] public void CursorDiameter_Is_Clamped()
{
    Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(0.01f));
    Assert.AreEqual(PointerMath.MaxCursorMetres, PointerMath.CursorDiameter(50f));
    Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(float.NaN));
    Assert.AreEqual(PointerMath.MinCursorMetres, PointerMath.CursorDiameter(-1f));
}
[Test] public void PressScale_Runs_From_1_To_083() { Assert.AreEqual(1f, PointerMath.PressScale(0f)); Assert.AreEqual(0.83f, PointerMath.PressScale(1f), 1e-5f); Assert.AreEqual(0.83f, PointerMath.PressScale(7f), 1e-5f); Assert.AreEqual(1f, PointerMath.PressScale(float.NaN)); }
[Test] public void CursorAlpha_Follows_Target() { Assert.AreEqual(0f, PointerMath.CursorAlpha(PointerTarget.None)); Assert.AreEqual(PointerMath.GlassCursorAlpha, PointerMath.CursorAlpha(PointerTarget.Glass)); Assert.AreEqual(1f, PointerMath.CursorAlpha(PointerTarget.Control)); }
[Test] public void Hand_Stub_Is_Shorter() { Assert.Less(PointerMath.StubLength(true), PointerMath.StubLength(false)); }
```

- [ ] **Step 2:** Coordinator runs `tools/test.sh EditMode PointerMath`; expected: compile error, `PointerMath` not found.
- [ ] **Step 3:** Implement `PointerMath` (diameter = 2 * d * tan(CursorDegrees / 2), clamped; NaN and non-positive give the minimum).
- [ ] **Step 4:** `tools/test.sh EditMode PointerMath`; expected: 6 passed.
- [ ] **Step 5:** Commit with Task 2 (one checkpoint: the pointer works end to end).

### Task 2: Ray style and landing dot

**Files:** Create `Runtime/Pointer/HudPointers.cs`, `PointerStyle.cs`, `PointerCursor.cs`; Modify `Runtime/Visor/VisorRaycaster.cs`, `Runtime/HudApp.cs`; Test `Assets/Hud/PlayTests/PointerTests.cs`.

**Interfaces:**
- Consumes: Task 1; `NearFarInteractor.TryGetCurveEndPoint(out Vector3)`, `TryGetCurveEndNormal(out Vector3)`, `TryGetCurrentUIRaycastResult(out RaycastResult)`, `handedness`; `CurveVisualController.noValidHitProperties / uiHitProperties / uiPressHitProperties / hoverHitProperties / selectHitProperties` (`LineProperties`: `smoothlyCurveLine`, `lineBendRatio`, `adjustWidth`, `startWidth`, `endWidth`, `adjustGradient`, `gradient`), `restingVisualLineLength`, `lineDynamicsMode`.
- Produces:

```csharp
// VisorRaycaster.cs: where a world ray meets the visor glass inside the HUD's area, whatever is drawn there.
public static bool TryGlassHit(Vector3 origin, Vector3 direction, out Vector3 worldPosition, out Vector3 worldNormal);

public sealed class HudPointers            // plain class, owned by HudApp
{
    public HudPointers(HudApp app);          // finds every NearFarInteractor in the scene, hands and controllers
    public IReadOnlyList<PointerCursor> Cursors { get; }
    public void Apply(Color accent);         // called from HudApp.Rebuild after Ui is made
    public void Dispose();
}
public static class PointerStyle { public static void Apply(CurveVisualController line, Color accent, bool hand); }
public sealed class PointerCursor : MonoBehaviour
{
    public void Bind(NearFarInteractor interactor, bool hand);
    public void SetColor(Color accent);
    public PointerTarget Target { get; }     // what it showed this frame
    public Vector3 Position { get; }
    public float Diameter { get; }
}
```

Decisions:
- `TryGlassHit` uses `VisorSurface.Raycast` at depth 0 with `WorldToSurface`, accepts the hit only if (u, v) lies inside `SectionLayout.Bounds(SectionFlow.Gap)`, and returns false when `Radius <= 0`. The normal points at the sphere centre, as in `RaycastSegment`.
- `PointerStyle.Apply`: every hit state gets `smoothlyCurveLine = false`, `lineBendRatio = 1`, widths `LineStartWidth` to `LineEndWidth`, and a gradient in the accent colour from alpha 0 at 0% to `LineAlpha` at 15% and held to 100%. `uiPressHitProperties` uses white at the same alphas. `noValidHitProperties` is the stub: `restingVisualLineLength = PointerMath.StubLength(hand)`, alpha `StubAlpha` at 0% falling to 0 at 100%.
- `PointerCursor` updates in `LateUpdate` and again in `Application.onBeforeRender`. Order: (1) interactor disabled or inactive: hide. (2) `TryGetCurrentUIRaycastResult` gives a valid result: `Control`, at the interactor's curve end point and normal. (3) else `TryGlassHit` along the interactor's ray origin and forward: `Glass`. (4) else hide. Diameter from `PointerMath.CursorDiameter(distance from Camera.main)`, times `PressScale(uiPressInput value)`. While `Glass`, also extend nothing: the line stays a stub; only the dot shows.
- The dot is one quad, a child of nothing (world space), lifted 1 mm along the normal, drawn with a runtime material on `Sprites/Default`-class unlit transparent shader already in the build (`Shader.Find("Hud/Visor UI")` is bent, so do not use it; use `UI/Default` with `ZTest Always` via `material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always)`), `renderQueue = 4000`. Texture: a 64 px generated disc with a 12% dark rim, made once and shared by all cursors.
- `HudApp.Awake` creates `Pointers = new HudPointers(this)` after `Rig.Build()`; `Rebuild` calls `Pointers.Apply(Ui.Primary)` or the accent accessor `Ui` exposes (use the existing public colour on `Ui` that maps to `ThemeTokens.Accent`; add none); `OnDestroy` disposes it.

- [ ] **Step 1: Write the failing scene tests** in `PointerTests.cs`, following the setup in `HudSmokeTests.cs` (load the scene, wait for `HudApp.Instance`):

```csharp
[UnityTest] public IEnumerator Every_Interactor_Has_A_Cursor()        // Cursors.Count == number of NearFarInteractor in scene, and > 0
[UnityTest] public IEnumerator Line_Stays_Visible_To_The_Hit()        // for each CurveVisualController: uiHitProperties.gradient.Evaluate(1f).a >= 0.75f and lineBendRatio == 1f
[UnityTest] public IEnumerator Idle_Line_Is_A_Faint_Stub()            // restingVisualLineLength == 0.2f (controller) / 0.15f (hand); noValidHitProperties.gradient.Evaluate(1f).a == 0f
[UnityTest] public IEnumerator GlassHit_Lands_On_The_Bent_Glass()     // ray from Camera.main through a section centre: TryGlassHit true; hit within 2 mm of VisorSurface.Bend of that centre in world space
[UnityTest] public IEnumerator GlassHit_Misses_Outside_The_Hud()      // ray 60 degrees to the side: false
[UnityTest] public IEnumerator GlassHit_Is_False_When_Flat()          // VisorRaycaster.SetSurface(..., radius: 0): false; restore after
[UnityTest] public IEnumerator Cursor_Hides_When_Interactor_Is_Disabled()
[UnityTest] public IEnumerator Pointers_Survive_Rebuild()             // app.Rebuild(); cursors non-null, same count, line still styled
[UnityTest] public IEnumerator Pointer_Shots()                        // aim a controller interactor's transform at a button centre and at bare glass; HudSmokeTests.Capture to pointer-hit.png, pointer-edge.png (a button in a corner section), pointer-idle.png
```

- [ ] **Step 2:** `tools/test.sh PlayMode Pointer`; expected: compile error.
- [ ] **Step 3:** Implement `TryGlassHit`, `PointerStyle`, `PointerCursor`, `HudPointers`, and the `HudApp` wiring.
- [ ] **Step 4:** `tools/test.sh` then `tools/test.sh PlayMode`; expected: all pass, and the three new pictures show a line reaching the button with a dot on it.
- [ ] **Step 5: Commit** `feat(vr): show where the pointer lands with a full-length ray and a dot`.

### Task 3: Haptics and the Haptics toggle

**Files:** Create `Runtime/Pointer/PointerHaptics.cs`; Modify `Core/State/AppState.cs`, `Runtime/EffectsSettingsPage.cs`, `Runtime/Pointer/HudPointers.cs`; Test `Assets/Hud/Tests/PhoneStateTests.cs` neighbour `HapticsStateTests.cs`, and `PlayTests/SettingsTests.cs`.

**Interfaces:**
- Produces: `public bool HapticsEnabled { get; set; } = true;` on `AppState`, headset-only exactly like `UsePhoneLocation` (saved in `state.json`, absent from `HudDocuments`, `HudDocumentBodies`, `HudDocumentRead` and `hud-contract.json`). `PointerMath` gains `public const float HoverHapticAmplitude = 0.15f, HoverHapticSeconds = 0.01f, PressHapticAmplitude = 0.4f, PressHapticSeconds = 0.02f;`.
- `public sealed class PointerHaptics { public PointerHaptics(NearFarInteractor interactor, Func<bool> enabled); public void Dispose(); }` subscribes to `interactor.uiHoverEntered` (tick only when the entered object has a `Selectable` in its parents) and to the press edge of `uiPressInput` while a UI result is current; sends through the interactor's `HapticImpulsePlayer` (`SendHapticImpulse(amplitude, duration)`), found with `GetComponentInParent`. Hands have no player: do nothing.
- Settings: a sixth row `rows.Toggle("Haptics", state.HapticsEnabled, ...)` after "Effects" on `EffectsSettingsPage`, and "Haptics" added to `RowLabels`.

- [ ] **Step 1: Failing tests:** `Haptics_Default_On_And_Round_Trip` (new `AppState` has it true; false survives the same save/load helper `PhoneStateTests` uses); `Haptics_Is_Not_In_The_Synced_Document` (the document built by `HudDocuments` for state has no `hapticsEnabled` key); in `SettingsTests`, the Effects page lists a "Haptics" row and pressing it flips `State.HapticsEnabled`.
- [ ] **Step 2:** run; expect failures. **Step 3:** implement. **Step 4:** `tools/test.sh` and `tools/test.sh PlayMode`; all pass; `settings-page-<n>.png` for Effects shows the row and still fits.
- [ ] **Step 5: Commit** `feat(vr): tick on hover and pulse on press, with a Haptics setting`.

### Task 4: Menus and tools pass

**Files:** Modify only what the pictures show wrong, expected in `Runtime/Ui/UiControls.cs`; Test `PlayTests/PointerTests.cs`.

- [ ] **Step 1:** Add `Pointer_Press_Shot`: hold the UI press on a button and capture `pointer-press.png` (dot at 83%, button in its pressed tint).
- [ ] **Step 2:** Add `Control_Sizes_Are_Reported`: for every `Button` on show in each shipped profile, in edit mode and on each settings page, log one summary line with the smallest height and width in degrees at the profile's distance (`VisorSurface.UnitsPerDegree`), and assert none is under `ThemeTokens.RowHeight` units (the project's own floor). The log is the report for the owner; 2.5 degrees is not asserted.
- [ ] **Step 3:** Coordinator reviews `pointer-*.png`, `edit-mode.png`, `settings-page-*.png`, `scan-readout.png`, `catalog.png` with the gamedev hard-eye list and `hz-immersive-designer`; each fault found becomes one fix here with its before and after picture. No fault, no change.
- [ ] **Step 4: Commit** `feat(vr): ...` naming the faults fixed, or fold the two tests into Task 3's commit if nothing changed.

### Task 5: Hands

**Files:** Create `Runtime/Hands/HudHands.cs`; Modify `Runtime/HudApp.cs`; Test `PlayTests/PointerTests.cs` (or `HandsTests.cs` if it passes 300 lines).

**Interfaces:**
- Produces: `public sealed class HudHands { public HudHands(HudApp app); public int Restyled { get; } public void Apply(Color accent); public void Dispose(); }`. It finds the `SkinnedMeshRenderer`s under the scene objects named `LeftHandQuestVisual` and `RightHandQuestVisual`, gives each one shared runtime copy of its material, and sets the existing `Unity_Hand` shader properties only (read the property names from the shader the material uses, under `Assets/Samples/XR Interaction Toolkit/3.5.1/Hands Interaction Demo/`): fill two dark greys (#2B2B2B and #555555) at 0.6 opacity, edge colour light grey (#E6E6E6), finger highlight colour the theme accent. No new shader. If the shader has no wrist fade, leave it and note that in the commit body.
- Hands' pointers are already covered by `HudPointers` (`hand: true` when the interactor sits under a hand object: decide by `GetComponentInParent<XRHandTrackingEvents>() != null`, else by the object path containing "Hand").

- [ ] **Step 1: Failing tests:** `Hands_Are_Restyled` (`Restyled == 2`; each hand renderer's material is not the shared asset and its edge colour is #E6E6E6); `Hand_Pointers_Use_The_Short_Stub` (0.15 m); `Hands_Shot` (enable the hand visuals at a fixed pose in front of the camera, capture `hands.png`).
- [ ] **Step 2 to 4:** run, implement, run; check `hands.png`.
- [ ] **Step 5: Commit** `feat(vr): grey outlined hands that point with the same cursor`.

### Task 6: Controllers

**Files:** Create `tools/fetch-meta-controllers.sh`, `Assets/Hud/Licenses/META-SDK-NOTICE.md`, `Core/Controllers/ControllerTouchState.cs`, `Runtime/Controllers/ControllerModels.cs`, `Runtime/Controllers/ControllerVisual.cs`; Modify repo `.gitignore` (add `/apps/vr/Assets/ThirdParty/` and `/apps/vr/Assets/ThirdParty.meta`), `Runtime/HudApp.cs`; Test `Tests/ControllerTouchStateTests.cs`, `PlayTests/ControllerTests.cs`.

**Interfaces:**

```csharp
namespace Hud.Core
{
    [Flags] public enum ControllerTouch { None = 0, Primary = 1, Secondary = 2, Thumbstick = 4, Thumbrest = 8, Trigger = 16 }
    public struct ControllerInput { public bool PrimaryTouched, SecondaryTouched, ThumbstickTouched, ThumbrestTouched, TriggerTouched, PrimaryPressed, SecondaryPressed, MenuPressed; public float Trigger, Grip, StickX, StickY; }
    public struct ControllerPose { public float Button1, Button2, Button3, Trigger, Grip, JoyX, JoyY; public ControllerTouch Marks; }
    public static class ControllerTouchState
    {
        /// Animator values clamped (0..1, stick -1..1, NaN to 0) and the marks to light. A pressed control is also marked.
        public static ControllerPose Resolve(ControllerInput input, bool leftHand);
    }
}
```

- `Resolve`: `Button1` = primary pressed, `Button2` = secondary pressed, `Button3` = menu pressed on the left hand and always 0 on the right (the Meta button is reserved). `Marks` has `Primary` when touched or pressed, likewise `Secondary`; `Thumbstick` when touched or the stick is past 0.1; `Trigger` when touched or `Trigger > 0.05`; `Thumbrest` when touched.
- Animator parameter names, exactly: `Button 1`, `Button 2`, `Button 3`, `Trigger`, `Grip`, `Joy X`, `Joy Y`.
- Input paths (`<XRController>{LeftHand}` / `{RightHand}`): `primaryButton`, `secondaryButton`, `menu`, `trigger`, `grip`, `thumbstick`, `primaryTouched`, `secondaryTouched`, `thumbstickTouched`, `thumbrestTouched`, `triggerTouched`. A missing control reads as false or 0.
- `tools/fetch-meta-controllers.sh`: prints the licence address `https://developers.meta.com/horizon/licenses/oculussdk/` and what will be downloaded, needs `--accept-licence` or a typed `yes`; downloads `https://npm.developer.oculus.com/com.meta.xr.sdk.core/-/com.meta.xr.sdk.core-210.0.0.tgz` to a temp folder, checks its SHA-256 against a value pinned in the script, and copies only the Touch Plus FBX, textures, animator controllers and animation clips with their `.meta` files into `Assets/ThirdParty/MetaTouchPlus/Resources/MetaTouchPlus/`. The exact file list comes from the package and from `research_notes/.../controller_models_and_touch.md`. It generates no assets; it only copies files.
- `ControllerModels` (plain class): `public ControllerModels(HudApp app); public bool UsingMetaModels { get; }`. For each hand, `Resources.Load<GameObject>("MetaTouchPlus/MetaQuestTouchPlus_Left")` (and `_Right`) and `Resources.Load<RuntimeAnimatorController>(...)`. When both load: instantiate under the scene's `Left Controller Visual` / `Right Controller Visual`, hide the `UniversalController` child, apply `GripOffsetPosition = (0, -0.020, 0.046)` and `GripOffsetEuler = (60, 0, 0)` (one pair of constants, mirrored on X where the model needs it), replace its materials with one runtime URP Lit material per hand that takes Meta's albedo texture, add `ControllerVisual`. When either is missing: leave the template model, log once `[HUD] Meta controller models not found; run tools/fetch-meta-controllers.sh`.
- `ControllerVisual : MonoBehaviour`: `public void Bind(Animator animator, bool leftHand, Color accent); public ControllerPose Current { get; }`. Reads the Input System actions each frame, calls `Resolve`, sets the seven floats, and shows a glow quad (the cursor's disc texture, accent colour, 8 mm) on the bone of each marked control. Bone names are read from the FBX (`b_button_a` style; exact names in the research notes); a bone not found skips its mark.

- [ ] **Step 1: Failing Core tests:**

```csharp
[Test] public void Pressed_Buttons_Drive_The_Animator() { var p = ControllerTouchState.Resolve(new ControllerInput { PrimaryPressed = true, Trigger = 0.5f, StickX = -2f }, true); Assert.AreEqual(1f, p.Button1); Assert.AreEqual(0f, p.Button2); Assert.AreEqual(0.5f, p.Trigger); Assert.AreEqual(-1f, p.JoyX); }
[Test] public void Menu_Moves_Only_On_The_Left() { var i = new ControllerInput { MenuPressed = true }; Assert.AreEqual(1f, ControllerTouchState.Resolve(i, true).Button3); Assert.AreEqual(0f, ControllerTouchState.Resolve(i, false).Button3); }
[Test] public void Touch_Lights_Its_Mark() { var p = ControllerTouchState.Resolve(new ControllerInput { SecondaryTouched = true, ThumbrestTouched = true }, false); Assert.AreEqual(ControllerTouch.Secondary | ControllerTouch.Thumbrest, p.Marks); }
[Test] public void A_Press_Without_Touch_Still_Marks() { Assert.AreEqual(ControllerTouch.Primary, ControllerTouchState.Resolve(new ControllerInput { PrimaryPressed = true }, true).Marks); }
[Test] public void Stick_And_Trigger_Mark_Past_Their_Thresholds() { Assert.AreEqual(ControllerTouch.None, ControllerTouchState.Resolve(new ControllerInput { StickX = 0.05f, Trigger = 0.02f }, true).Marks); Assert.AreEqual(ControllerTouch.Thumbstick | ControllerTouch.Trigger, ControllerTouchState.Resolve(new ControllerInput { StickY = 0.5f, Trigger = 0.3f }, true).Marks); }
[Test] public void NaN_Reads_As_Zero() { var p = ControllerTouchState.Resolve(new ControllerInput { Trigger = float.NaN, Grip = float.NaN, StickX = float.NaN }, true); Assert.AreEqual(0f, p.Trigger); Assert.AreEqual(0f, p.Grip); Assert.AreEqual(0f, p.JoyX); Assert.AreEqual(ControllerTouch.None, p.Marks); }
```

- [ ] **Step 2: Failing scene tests:** `Models_Fall_Back_When_Files_Are_Missing` (when `Resources.Load` finds nothing: `UsingMetaModels` false, the `UniversalController` objects are active, no error logged); `Meta_Models_Replace_The_Template` (`Assert.Ignore` when the files are absent; else `UsingMetaModels`, template hidden, an `Animator` with the seven parameters under each controller visual); `Controllers_Shot` (`controllers.png` with both controllers in front of the camera).
- [ ] **Step 3:** Implement Core, then the script, `.gitignore`, the notice, then the runtime classes and `HudApp` wiring.
- [ ] **Step 4:** `tools/test.sh`, then PlayMode without the files (fallback passes, one test ignored), then run the script and PlayMode again (all pass); `git status` shows nothing under `Assets/ThirdParty`.
- [ ] **Step 5: Commit** in two checkpoints: `feat(vr): controller touch and button state in Hud.Core`, then `feat(vr): Meta Touch Plus models with moving buttons and touch marks`.

### Task 7: Headset proof and documents

**Files:** Modify `PRD.md` (6.6: ray wording, cursor, haptics, hands pinch; section 10 item 3 split), `apps/vr/CLAUDE.md` (architecture lines for `Pointer/`, `Hands/`, `Controllers/`; the fetch script; new shot names; the fallback), spec status line.

- [ ] **Step 1:** `tools/build.sh --dev`, `tools/deploy.sh`. Before the first headset run of the new build, install the build from `main` and capture a frame-time baseline (`metavr perf`, Wi-Fi adb, cable unplugged, per the metavr server notes); then the same for this build. Limit: median under 12.5 ms and slowest 1% under 13.9 ms. Over the limit: the change that costs it is reduced or removed.
- [ ] **Step 2:** Give the owner the checklist from the spec (section 5) and tune the grip offset, line width, dot size and haptic strength from their answers. Each tuning round is one commit.
- [ ] **Step 3:** Update the documents; `tools/test.sh` and `tools/test.sh PlayMode` pass; **Commit** `docs(vr): record the pointer, hands and controller models`.
