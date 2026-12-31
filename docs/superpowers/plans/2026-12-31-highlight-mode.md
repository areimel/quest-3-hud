# Highlight Mode Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

## Context

The owner wants a third visor mode, **Highlight**, that puts a room-pinned bracketed box and label on every person and everyday object the headset recognises, in the manner of fused thermal / night-vision goggles. The design (option B, boxes pinned in the room, Ultralytics YOLO11n shared with Scan) was approved on 2026-12-31 after a builder check and a Codex adversarial review. This plan turns it into tasks. Nothing has been built or measured on a headset; three owner headset checks gate the stages.

**Goal:** Add the `highlight` visor mode with a reusable `Highlighter`, and swap the shared detector to YOLO11n.

**Architecture:** Geometry, tracking and look rules are plain C# in `Hud.Core` (`Core/Highlight/`) with EditMode tests. `Runtime/Highlight/Highlighter` ticks an `ICameraFeed` and `IObjectDetector`, turns each result into room sightings using the capture-time pose of that result's own frame, feeds `HighlightTracker`, and `HighlightMarks` draws one flat canvas per track under a new scene-root `HudRig.WorldLayer`. `ObjectDetector` becomes model-agnostic through a `DetectorModel` description.

**Tech Stack:** Unity 6000.3.31f1, URP, C# 9, `com.unity.ai.inference` 2.6.1, AR Foundation 6.5 + `com.unity.xr.meta-openxr` 2.5.1, NUnit (EditMode + PlayMode), Ultralytics (export only, Python venv outside the repo).

**Spec:** `docs/superpowers/specs/2026-12-31-highlight-mode-design.md` (section numbers below refer to it).

## Global Constraints

- All `apps/vr/CLAUDE.md` rules: HUD built from code; logic in `Hud.Core` (`noEngineReferences: true`, vectors are `System.Numerics` as in `Core/Layout/SwayMath.cs`) with tests; colours and sizes only from `ThemeTokens` through `Ui`; files under about 300 to 400 lines; C# 9; no post-processing, no new shader keywords; a mode leaves nothing behind on `Exit` and draws nothing while suspended.
- No blinking, flashing or constant pulsing. Label text never smaller than `TextStyle.Small`.
- This mode never stores, sends or logs a picture, and never says more than the class name ("person").
- One Unity process at a time; one `pnpm install` at a time. Subagents run neither, nor Gradle; the lead runs `apps/vr/tools/test.sh` between tasks.
- Subagents run on Sonnet, Haiku or Opus, never Fable; `model` set on every Agent call.
- Commits: branch `feature/highlight-mode`, subject `[real-world-object-highlighting-with-yolo] type(scope): summary`, descriptive body, files staged by name, never amend. Leave `.claude/settings.json`, `reports/`, `research_notes/` untracked.
- Going back to YOLOX-Tiny is the owner's decision only.
- Values fixed by the spec: input 416; output `1 x 84 x 3549`; `MinConfidence 0.35`, IoU `0.45`, `MaxResults 20`; letterbox top-left, grey 114; max 8 marks; near limit 0.5 m; assumed distance 3 m; show after 2 pictures; in-view fade 600 ms; out-of-view hold 3000 ms; assumed tracks half those; pose history 500 ms; `CameraLatencyMs` 30; at most 8 candidates x 3 depth rays.

## Review Focus

Each line has its test in the named task.

1. **Detector stalls or dies while marks are up** — marks must fade on the tracker's own clock, not stay forever. (Task 7: `Tick_ExpiresTracksWhenNoResultsArrive`.)
2. **Suspend (alert or edit mode) while a result is in flight** — that result must be discarded on resume; no mark from a picture taken before the pause. (Task 10: `SuspendDuringResult_DiscardsIt`.)
3. **Depth unavailable (scene permission refused) or returns a far wall for a person who moved** — mode still works with assumed 3 m; an implausible jump is rejected and the track keeps its point. (Task 7: `NoDepth_KnownTrackKeepsItsPoint`; Task 9: `NoDepth_NewThingIsAssumedAndShowsNoDistance`.)
4. **Two people standing close / crossing** — boxes must not swap; an ambiguous box matches nothing. (Task 7: `CrossingPeople_DoNotSwap`, `AmbiguousBox_MatchesNothing`.)
5. **Fast Scan → Highlight → Scan switching and a theme rebuild mid-mode** — no leftover nodes under `ToolLayer` / `WorldLayer`, no detector handed the other model's compiled graph. (Task 10: `FastSwitching_LeavesNoNodes`; Task 3: `ModelCache_IsKeyedByModel`.)

---

## Revisions after the Codex review (2026-12-31)

**This section overrides the task text below wherever they differ.** Codex reviewed the plan against the source; 19 findings were taken, in the form below.

**Order of work (replaces the Execution section's Stage 2 and 3 order).** Task 5 → Task 6 → Task 8 → owner check 2 → Task 7 → Task 9 → Task 10. Task 6 and Task 7 both use Task 5's `CaptureCamera`, so nothing in Stage 2 runs in parallel with Task 5. The tracker (Task 7) is built after owner check 2, as spec 5.9 says.

**One drawing path from the start (Tasks 5, 8, 9).** Task 5 also creates `Core/Highlight/HighlightLooks.cs` (moved from Task 7, with its tests) and:

```csharp
public struct MarkData { public int Id; public int ClassId; public HighlightLook Look; public Vector3 Position;
  public float Width, Height; public bool Measured; public float Opacity; }   // Hud.Core, System.Numerics
// HighlightMarks
public void Set(IReadOnlyList<MarkData> marks, Func<int, string> label, Pose head);
```

`HighlightMarks` is a pool of 8 canvases keyed by `MarkData.Id` from Task 8 on. In Task 8 the highlighter fills the list straight from sightings (id = box index, opacity 1); in Task 9 from `tracker.Tracks` and `PositionAt`. `HighlightTrack` is not seen by the marks.

**Task 2.** Run `apps/vr/tools/test.sh` once after the export so Unity writes the `.meta` files, and commit each asset with its `.meta` in the Task 2 commit.

**Task 3.**
- `DetectorModel` is immutable (private constructor, get-only properties); the cache key is the instance.
- Every `IObjectDetector` implementer gains `ResultFrame` in this task (`FakeDetector` here, not in Task 6).
- `Yolo11n_MatchesThePythonBoxes`: the reference must hold at least one box with confidence >= 0.5 (fail otherwise); matching is one-to-one (a detection is used once); and no Unity detection with confidence >= 0.6 may be without a reference box of its class at any confidence.
- `ModelCache_IsKeyedByModel` runs in both orders (YOLOX then YOLO11n, YOLO11n then YOLOX), and asserts a second detector of the same model reuses the compiled graph (expose the cache count to tests through an `internal` property).

**Task 4.**
- `MissedFrames` becomes `LongFrames` (frames longer than 1.5 x the target), and the line also shows the worst frame in the window: `"4.2/s  age 180 ms  13.9 ms  worst 16.1  long 0  12L/2ms"`. The pass mark reads "no long frames". `Reset` is called when the budget changes and when a mode resumes, so a pause is not counted.
- The dev action is created only when `Debug.isDebugBuild`, disposed with the others in `HudInput`, and both modes unsubscribe on `Exit`. `DetectorSpeedLine.Set` does nothing when `Draw` built nothing.
- Highlight mode (Task 8) cycles the budget with the same button.

**Task 5.** Add `Tests/CameraShotTests.cs` in Task 6 (it needs `CameraShot`): for a head with translation, yaw, pitch and roll, a lens with a non-identity rotation and an off-centre principal point, `CameraShot.Ray(x, y)` equals `head.rotation * lens.HeadDirection(x, y)` from the lens's world position, and `SightingMaths.Direction(shot.Camera, x, y)` equals the same direction within 1e-4. This checks the Core maths against the existing, independent `CameraLens` code. `CanvasUnits` assertions use a 1e-2 tolerance.

**Task 6.**
- `CameraShot` gains `public long Id;` (counts up for every picture a feed takes, never reused). The highlighter ignores a result whose shot id is not newer than the last one it used, or whose `CaptureMs` is before its last `Start`. A texture reference alone does not prove a picture is new.
- **The capture pose uses the fixed 30 ms rule in this version.** `XRCpuImage.timestamp`'s clock is not documented against the pose clock, and "the difference looks plausible" does not prove they are the same clock. `QuestCameraFeed` instead logs once, as numbers only, the mean and spread of (image timestamp − `Time.realtimeSinceStartupAsDouble`) over its first 30 pictures, and the dev line shows that spread. Using the stamp is a follow-up the owner decides after owner check 2. `CameraShot.FromTimestamp` and the `PoseSource` string are dropped. *(My call; the spec allowed either.)*
- The whole shot (pose from the history at now − 30 ms, lens, id, time) is taken in `Acquire`, before the conversion, as `pendingHead` is today. The pose history is cleared in the existing "long gap or clock stepped backwards" branch of `Tick`.
- Add `public static CameraLens CameraLens.FromView(CameraView view)` for the synthetic feeds (`CameraLens.From` takes pixel intrinsics); the headset keeps its real lens.
- `HudRig.WorldLayer` is destroyed in the rig's teardown (it is not a child, so it would otherwise be orphaned); the smoke test also asserts it is gone after the rig is destroyed. `HudRig.Head` returns null until the head is found. Marks build their own world-space canvases with no raycaster; `NewCanvas` is not reused because it always adds one.

**Task 8.**
- Step order inside the task: fakes → mode, highlighter and marks → registry line, mode id, contract and TypeScript last, so every intermediate state compiles. All in one commit.
- **Placement uses the centre ray.** The three depth rays give three distances from the lens; the median distance is applied along the box's *centre* ray (`SightingMaths.OnRay`). A hit point from an off-centre ray is never used as the mark's position. `RoomDetector`'s fake depth returns where each ray really meets the target's plane, not the target's centre, and a test (`Mark_IsCentredWhenOnlyOffCentreRaysHit`) turns the centre ray's hit off.
- Rays: boxes are ranked (living first, then confidence), own-body and too-near ones dropped where that is known without depth, the first 8 kept, then at most 24 rays cast. A test counts the casts with 20 boxes in the result.
- The result's age on the dev line is measured from the shot's `CaptureMs`.
- `Ui.Bracket` and `Ui.Brackets` gain an optional `float weight = 1f` that scales the line thickness (`live` only changes colour today). Existing callers are unchanged.
- Scene tests wait out the mode-name notice the host raises on a switch (it suspends the mode), as `ScanModeTests` does, and assert the mode really started before checking marks.
- `Mark_LandsOnTheTargetsProjection` also asserts the mark's four corners project onto the target's corners within 2% of the image, so a wrong size or a flipped axis fails.

**Owner check 2** also covers: depth on a person (does the distance read the person or the wall behind), a thing just inside and just outside 0.5 m, and the logged timestamp spread.

**Task 7.**
- Misses are judged when a result arrives, with that result's capture camera: a track that projects inside the picture and got no box is "missed in view"; one that projects outside is "unseen". With no results at all (a stall) every track is unseen and goes after `UnseenMs`. `Tick(nowMs)` therefore needs no camera. The highlighter keeps calling `Tick` and redrawing marks when the feed or detector reports a `Problem`.
- `CrossingPeople_DoNotSwap` is replaced by two tests. `PassingPeople_KeepTheirIds`: two persons at 2 m and 3.5 m pass each other in the picture while their boxes never contain each other's projected point; ids stay. `OverlappingPeople_AreLeftUnassigned`: when both projected points fall inside both boxes, neither box is matched and no new track starts; the result is the same whichever order the boxes arrive in. Keeping an identity through a full overlap is not promised.
- `DepthJump_IsRejected` asserts: the box matched the same track; position unchanged; no second track appeared; and a following sighting at 2.1 m does move it. Add `SidewaysMove_AtTheSameRange_IsFollowed`.
- `Cap` tests assert at most 8 tracks have `Opacity > 0` at every tick while a newcomer replaces a shown one.
- Tests for the expiry boundaries: 599 ms and 601 ms in view; 2999 ms and 3001 ms unseen; half those for assumed tracks.

**Task 9.**
- Tracking loss and origin change: new `Runtime/Highlight/TrackingWatch.cs` — `bool Valid` (head `isTracked` from `InputDevices.GetDeviceAtXRNode(XRNode.Head)`; true when there is no device, as in the editor) and `event Action OriginChanged` (`XRInputSubsystem.trackingOriginUpdated`), subscribed in `Start`, released in `Stop`/`Dispose`. `HighlightSources` carries it so tests pass a fake. On either signal the highlighter clears tracks, marks and pose history and drops the result in flight; while not valid it shows no marks. `HudRig.Recentre()` only moves the HUD and must not clear anything (test both).
- After `Match`: order all candidates (shown tracks first with the cap margin, then living, then confidence), keep 8, cast rays for those only.
- `OwnHand_IsNotMarked` asserts no track exists (not just no canvas), and a second case covers an unmeasured person whose box touches the bottom edge.
- The earlier placement tests are advanced through two pictures and the fade-in before they assert.

**Task 10.** `SuspendDuringResult_DiscardsIt` first shows a mark, then starts a result on a moved target, suspends, resumes, and asserts the old result adds nothing toward the two-picture rule. Suspension is tested through an alert and through edit mode. Node checks run a frame later, after deferred destroys. `Exit` twice, and input handlers gone after `Exit`.

**Owner check 3** also covers frame time with eight marks up, unplugged and warm.

**Not taken from Codex.** Seven of its "high" findings quoted a name from the plan and the identical name from the source as a mismatch (the model file name and flags, the test photo and its labels, `ObjectDetector`'s members, the decoder and head names, the fake feed's members, the camera type names, the registry and id names); there is nothing to change. It asked to "verify the Kotlin check": done while planning, `apps/android` has no visor-mode list. `VisorModeTests`' made-up id `thermal` is test data for the cycling rule and stays.

---

## File Structure

All paths under `apps/vr/Assets/Hud/` unless they start with `apps/`, `packages/`, `docs/` or `PRD.md`.

| File | Responsibility |
| --- | --- |
| `apps/vr/tools/export-detector.sh` (new) | Export YOLO11n ONNX in a venv outside the repo, assert shape, write reference boxes |
| `Resources/hud/scan/detector-yolo11n.onnx` (new) | The model |
| `Licenses/AGPL-3.0-ultralytics-yolo11n.md` (new) | Licence + source notice, same commit as the model |
| `PlayTests/Data/yolo11n-reference.json` (new) | Python's boxes for `test-photo.jpg` |
| `Core/Scan/DetectorModel.cs` (new) | Model description + `DetectorBudget` |
| `Core/Scan/DetectorSpeed.cs` (new) | Results/s, result age, frame time, missed frames |
| `Runtime/Scan/ObjectDetector.cs` (modify) | Takes a `DetectorModel`; keyed compile cache; budget; `ResultFrame` |
| `Runtime/Scan/DetectorSpeedLine.cs` (new) | Dev-build-only readout line on `ToolLayer` |
| `Runtime/Scan/ScanSources.cs` (modify) | `ICameraFeed.TryGetShot`, `IObjectDetector.ResultFrame` |
| `Runtime/Scan/CameraShot.cs` (new) | Frame record struct + `PoseHistory` |
| `Runtime/Scan/FramePair.cs`, `QuestCameraFeed.cs`, `StillCameraFeed.cs`, `DepthLocator.cs` (modify) | Shots per texture, world rays, hit points |
| `Runtime/HudRig.cs` (modify) | `WorldLayer` at scene root |
| `Core/Highlight/Sighting.cs`, `SightingMaths.cs`, `HighlightTracker.cs`, `HighlightLooks.cs` (new) | Spec 5.2 Core |
| `Core/Visor/VisorModes.cs` (modify) | `VisorModeIds.Highlight` |
| `Runtime/Highlight/Highlighter.cs`, `HighlightMarks.cs`, `HighlightMode.cs` (new) | Spec 5.2 Runtime (`HighlightSources` lives in `HighlightMode.cs`) |
| `Runtime/Modes/VisorModeRegistry.cs` (modify) | One line |
| `packages/schema/hud-contract.json`, `packages/schema/src/contract.ts` (modify) | `visorModes.order` |
| `Tests/*` and `PlayTests/Highlight*.cs` (new) | Per task below |
| `PRD.md`, `apps/vr/CLAUDE.md` (modify) | Spec 5.7 |

Reused as-is: `DetectionDecoder.Decode(..., channelsFirst: true, ...)` and `NonMaxSuppress` (`Core/Scan/DetectionDecoder.cs`), `Ui.Brackets(parent, arm, live)` (`Runtime/Ui/UiMarks.cs`; `live: true` is the theme's warm `Live` colour, default is the neutral bracket colour), `CameraLens.HeadDirection`, `HudApp.FlatUi`, `Ui.Node` / `Ui.Remove`, `ScanPermissions`, `ScanBackends`, `CameraFeeds.Create`, the status-line pattern in `ScanOverlay.DrawStatus`, `RetryBudget`.

Note found while planning: `apps/android` has no visor-mode list (grep is empty), so spec 5.7's "Kotlin side" needs no change; Task 8 re-checks with a grep.

---

## Task 0: Land the plan and have Codex attack it

- [ ] Copy this plan to `docs/superpowers/plans/2026-12-31-highlight-mode.md`.
- [ ] Bundle the plan, the spec and the source files named above into one file in the scratchpad and pipe it to `codex exec --skip-git-repo-check -C <scratchpad>` on stdin with an adversarial brief and an instruction to run no commands (the sandbox workaround that worked for the design review).
- [ ] Fold accepted findings into the plan; add a short "What the review changed" section, including anything rejected and why.
- [ ] Commit: `docs(vr): build plan for the Highlight visor mode`.
- [ ] Tell the owner what changed before starting Task 1. If a finding changes what gets built (not how), stop and ask.

---

# Stage 1 — Detector swap and speed readout

## Task 1: PRD

**Files:** Modify `PRD.md` (§6.7 near line 235; the privacy paragraph near line 292; the "Later visor modes" line near 347).

- [ ] §6.7: add a **Highlight mode** paragraph (room-pinned brackets + class label + distance on every recognised person and object; nothing to aim or press; people and animals look different from objects; camera sees less than the wearer; at most 8 marks; shapes and whole-room tint are later). State the detector is YOLO11n (Ultralytics, AGPL-3.0) shared with Scan, and that "a mode adds a head-locked overlay" now has the exception of room-pinned marks under `WorldLayer`.
- [ ] Privacy paragraph: Highlight mode stores, sends and logs no picture and identifies no one.
- [ ] Commit: `docs: add the Highlight mode to the PRD`.

## Task 2: Export script, model file, licence notice, reference boxes

**Files:** Create `apps/vr/tools/export-detector.sh`, `Resources/hud/scan/detector-yolo11n.onnx`, `Licenses/AGPL-3.0-ultralytics-yolo11n.md`, `PlayTests/Data/yolo11n-reference.json`. Modify `README.md` licence section (one sentence: the YOLO11n model file is AGPL-3.0, see the notice).

**Produces:** the ONNX file; reference JSON `{"ultralytics": "<version>", "boxes": [{"label","classId","confidence","x","y","width","height"}]}` with boxes normalised to the photo, y down.

This task downloads from PyPI and the Ultralytics release (public files only; nothing about this project is sent). The lead runs it, not a subagent.

- [ ] **Step 1:** Write the script. It creates a venv at `${XDG_CACHE_HOME:-$HOME/.cache}/hud-detector-export/venv`, installs `ultralytics`, `onnx`, `onnxruntime` at exact pinned versions (pin the current release at the time of writing and record it in the script and the notice; `nms=False` semantics are version-specific), runs Python with `-I`, and exports `yolo11n.pt` with `imgsz=416 opset=15 simplify=True dynamic=False nms=False half=False`.
- [ ] **Step 2:** In the same script, assert with `onnx`: one input `1x3x416x416`, one output `1x84x3549`, and that the model's class names equal `Resources/hud/scan/labels.txt` line for line. Exit non-zero otherwise.
- [ ] **Step 3:** In the same script, produce the reference: load `Resources/hud/scan/test-photo.jpg` (1280x960), scale to 416x312, paste at the top-left of a 416x416 canvas of grey 114, RGB, 0..1, channels first; run with `onnxruntime`; decode (best class score >= 0.35, divide x,w by 416 and y,h by 312), class-wise NMS at IoU 0.45, keep 20; write the JSON.
- [ ] **Step 4:** Run it. Expected: exit 0, the ONNX at about 10 to 11 MB, a reference file whose boxes include `laptop` or `cup` (the existing test's expectation for this photo). If the reference has neither, stop and report.
- [ ] **Step 5:** Write the notice: model name, upstream URL, Ultralytics version, AGPL-3.0, export command, date, and that `detector.onnx` (YOLOX-Tiny, Apache-2.0) remains.
- [ ] **Step 6:** Commit model, `.meta` files (generated by the next Unity run; commit them with Task 3 if not yet present), script, notice, reference, README line together: `feat(vr): add the YOLO11n detector model and its export script`.

## Task 3: Model description, keyed cache, budget, `ResultFrame`

**Files:** Create `Core/Scan/DetectorModel.cs`, `Tests/DetectorModelTests.cs`, `PlayTests/DetectorReferenceTests.cs`. Modify `Runtime/Scan/ObjectDetector.cs`, `Runtime/Scan/ScanSources.cs`, `PlayTests/ScanFakes.cs` (`FakeDetector`), `Tests/DetectionTests.cs` (or its decoder test file).

**Interfaces — Produces:**

```csharp
namespace Hud.Core {
  public sealed class DetectorModel {
    public string Resource;      // under Resources, no extension
    public int InputSize;        // 416
    public float PixelScale;     // multiply the 0..1 texture by this: 255 YOLOX, 1 YOLO11
    public bool Bgr;             // true YOLOX
    public int ClassCount;       // 80
    public bool YoloxHead;       // true: 5+classes per box, boxes first, needs YoloxHead.Expand
    public int BoxCount { get; } // YoloxHead.BoxCount(InputSize) for both (3549 at 416)
    public int RawValues { get; }// BoxCount * ((YoloxHead ? 5 : 4) + ClassCount)
    public static readonly DetectorModel YoloxTiny;  // "hud/scan/detector"
    public static readonly DetectorModel Yolo11n;    // "hud/scan/detector-yolo11n"
    public static readonly DetectorModel Shared = Yolo11n;   // the one constant both modes use
  }
  public struct DetectorBudget {
    public int Layers; public double Milliseconds;
    public static readonly DetectorBudget[] Presets; // {12, 2.0}, {24, 4.0}, {48, 6.0}
    public static DetectorBudget Shared;             // starts at Presets[0]; both modes read it every slice
  }
}
// Hud
public ObjectDetector(BackendType? backend = null, DetectorModel model = null) // null = DetectorModel.Shared
interface IObjectDetector { ...; Texture ResultFrame { get; } } // the texture the latest result was computed from; null before the first
```

- [ ] **Step 1: failing EditMode tests** in `DetectorModelTests`:
  - `Yolo11n_HasTheExportedShape`: `BoxCount == 3549`, `RawValues == 84 * 3549`, `PixelScale == 1f`, `!Bgr`, `!YoloxHead`.
  - `YoloxTiny_KeepsTodaysValues`: `RawValues == 85 * 3549`, `PixelScale == 255f`, `Bgr`, `YoloxHead`.
  - `Shared_IsYolo11n`.
  - `Decode_ReadsAnUltralyticsLayout`: build `float[84 * 3]` channels-first with box 1 = cx 208, cy 156, w 104, h 78, class 0 score 0.9; `DetectionDecoder.Decode(data, 3, 80, true, 416, 312, 0.35f, into)` gives one detection with `ClassId 0`, `X 0.5`, `Y 0.5`, `Width 0.25`, `Height 0.25`.
- [ ] **Step 2:** `apps/vr/tools/test.sh EditMode DetectorModel` → FAIL (type missing).
- [ ] **Step 3:** Implement `DetectorModel` / `DetectorBudget`.
- [ ] **Step 4:** Refactor `ObjectDetector`: remove `InputSize`, `ClassCount`, `LayersPerTick`, `MillisecondsPerTick` constants in favour of the model and `DetectorBudget.Shared`; replace `s_model` with `static Dictionary<DetectorModel, Model>`; `Compile` skips the multiply when `PixelScale == 1`; `Submit` uses the BGRA swizzle only when `Bgr`; `Publish` calls `YoloxHead.Expand` then `Decode(channelsFirst: false)` when `YoloxHead`, otherwise `Decode(_raw, BoxCount, ClassCount, true, ...)` directly; set `ResultFrame = _submitted` in `Publish`. Letterboxing is unchanged. Update the class summary. Keep the file under 400 lines (it is 397 now: move `Compile` and the cache into a small `internal static class DetectorModels` in the same folder if needed).
- [ ] **Step 5: PlayMode tests** in `DetectorReferenceTests` (pattern: `ScanPipelineTests.Pipeline`, `ScanBackends.All`):
  - `Yolo11n_MatchesThePythonBoxes(backend)`: every reference box with confidence >= 0.5 has a detection of the same class with centre and size within 0.03 and confidence within 0.15.
  - `ModelCache_IsKeyedByModel`: create a `YoloxTiny` detector, get a result, dispose; create a `Yolo11n` detector, get a result; both find `laptop` or `cup`, neither sets `Problem`.
- [ ] **Step 6:** `apps/vr/tools/test.sh` and `apps/vr/tools/test.sh PlayMode` → all pass, including the existing `ScanPipelineTests` and `ScanModeTests` (now on YOLO11n). If the reference test fails on box position, the preprocessing is wrong: fix it, do not widen the tolerance.
- [ ] **Step 7:** Commit: `feat(vr): run the detector from a model description and switch to YOLO11n`.

## Task 4: Speed figures and the development line

**Files:** Create `Core/Scan/DetectorSpeed.cs`, `Tests/DetectorSpeedTests.cs`, `Runtime/Scan/DetectorSpeedLine.cs`. Modify `Runtime/Scan/ScanMode.cs`, `Runtime/HudInput.cs`.

**Interfaces — Produces:**

```csharp
public sealed class DetectorSpeed {            // Hud.Core
  public DetectorSpeed(float targetFrameMs);   // 1000f / 72f on the headset
  public void Frame(long nowMs, float frameMs);
  public void Result(long nowMs);
  public void Reset();
  public float ResultsPerSecond { get; }       // over the last 5 s
  public long ResultAgeMs(long nowMs);         // -1 before the first
  public float FrameMs { get; }                // mean over the last 1 s
  public int MissedFrames { get; }             // frames longer than 1.5 x target since Reset
  public string Line(long nowMs, DetectorBudget budget, string poseSource); // "4.2/s  age 180 ms  13.9 ms  missed 0  12L/2ms  <poseSource>"
}
public sealed class DetectorSpeedLine {        // Hud; draws only when Debug.isDebugBuild
  public DetectorSpeedLine(HudApp app);
  public void Draw(); public void Hide(); public void Set(string text);
}
// HudInput: public event Action DevBudgetPressed;  // dev builds only: <XRController>{LeftHand}/{PrimaryButton}, <Keyboard>/b
```

- [ ] **Step 1: failing tests:** `ResultsPerSecond_CountsTheLastFiveSeconds` (results at 0, 250, ... 4750 ms → 4.0 at 5000), `ResultAge_IsMinusOneBeforeAResult`, `MissedFrames_CountsLongFramesOnly` (frames 13.9, 13.9, 27.8 at target 13.89 → 1), `FrameMs_IsTheOneSecondMean`, `Reset_ClearsEverything`.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement. **Step 4:** run → PASS.
- [ ] **Step 5:** `DetectorSpeedLine`: one `TextStyle.Small` label in a `ui.Panel` at the bottom centre of `Rig.ToolLayer`, built with `app.FlatUi`; `Draw` is a no-op unless `Debug.isDebugBuild`. Confirm X (`LeftHand/PrimaryButton`) is unbound in `HudInput`; if it is taken, use the next free button and say so in the commit body.
- [ ] **Step 6:** `ScanMode`: own a `DetectorSpeed` and a `DetectorSpeedLine`; call `Result` when `ResultId` changes and `Frame` each `Tick`; draw in `Redraw`, hide on suspend and `Exit`; on `DevBudgetPressed` step `DetectorBudget.Shared` through `Presets` and `Reset` the figures. Subscribe in `Enter`, unsubscribe in `Exit`.
- [ ] **Step 7:** `apps/vr/tools/test.sh` and `PlayMode`; look at `Logs/shots/scan-lock.png` (the editor is a debug build, so the line shows; check it does not collide with the status block).
- [ ] **Step 8:** Commit: `feat(vr): show detector speed in development builds`.

### Owner check 1 (gate)

- [ ] Ask the owner before building and deploying (`apps/vr/tools/build.sh`, `deploy.sh`; development build). Give the checklist: in Scan mode, unplugged, after two minutes of warm-up, read results/s, frame ms and missed frames at each of the three budgets (X cycles them); confirm brackets still land on objects and labels are right.
- [ ] **Pass mark (owner may change): >= 4 results/s with no missed frames at 72 Hz.** Set `DetectorBudget.Shared` to the best passing preset and commit. If none passes: add a `Yolo11n320` description (`imgsz=320`, output `1x84x2100`, re-export + reference) and re-check; if that fails, the owner decides between YOLOX-Tiny and a slower Highlight. Do not start Stage 2 until the owner answers.

---

# Stage 2 — Placement with plain marks

## Task 5: Sighting maths

**Files:** Create `Core/Highlight/Sighting.cs`, `Core/Highlight/SightingMaths.cs`, `Tests/SightingMathsTests.cs`.

**Interfaces — Produces** (`System.Numerics` `Vector3`, `Quaternion`; image points 0..1, y down; Unity's left-handed axes, +z forward — use only `Vector3.Transform` and `Quaternion.Conjugate`, no handedness-specific helpers):

```csharp
public struct Sighting { public int ClassId; public float Confidence; public Vector3 Position;
  public float Width, Height; public bool Measured; public long CaptureMs; public Detection Box; }
public struct CaptureCamera {              // one picture's camera, in world space
  public Vector3 Position; public Quaternion Rotation;   // of the lens, not the head
  public float FocalX, FocalY, CentreX, CentreY;         // as CameraLens: fractions of the image
}
public static class SightingMaths {
  public static Vector3 Direction(CaptureCamera cam, float x, float y);               // unit, world
  public static bool TryProject(CaptureCamera cam, Vector3 point, out float x, out float y); // false behind the camera
  public static bool InView(float x, float y, float margin = 0f);
  public static void Size(CaptureCamera cam, Detection box, Vector3 target, out float width, out float height);
  public static Vector3 OnRay(CaptureCamera cam, float x, float y, float distance);   // spec 5.4.5
  public static float CanvasScale(float headDistance, float metresPerUnit);           // d x metresPerUnit
  public static float CanvasUnits(float metres, float headDistance, float metresPerUnit);
  public static bool IsOwnBody(Detection box, bool isPerson, bool measured, float cameraDistance); // 5.1 hand rule
}
```

- [ ] **Step 1: failing tests:**
  - `Project_RoundTripsDirection`: for (0.2, 0.3), (0.5, 0.5), (0.9, 0.8) with an off-centre lens and a rotated camera, `TryProject(cam, cam.Position + Direction(...) * 2.5f)` returns the same point within 1e-4.
  - `Project_FailsBehindTheCamera`.
  - `Size_CentredBoxAtTwoMetres`: focal 1.0 (fraction), box width 0.25, target 2 m on the optical axis → width 0.5 m within 1e-3.
  - `Size_OffAxisWideBox_UsesThePlaneFacingTheCamera`: box centred at x 0.85, width 0.3; width equals the difference of the two edge rays cut by the plane through the target with the camera's forward as normal.
  - `OnRay_KeepsTheDistanceFromTheCamera`.
  - `CanvasUnits_AtToolLayerDistanceMatchesToolLayerUnits`: `CanvasUnits(0.3f, 1f, 0.001f) == 300`; at 3 m with `CanvasScale` 0.003, 0.9 m is also 300 units.
  - `IsOwnBody`: person, measured, 0.4 m → true; person, measured, 0.6 m → false; person, not measured, box bottom edge at 1.0 → true; person, not measured, bottom at 0.9 → false; non-person at 0.3 m → false.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement (`Size` = bounds, along the camera's right and up, of the four corner rays cut by that plane). **Step 4:** run → PASS.
- [ ] **Step 5:** Commit: `feat(vr): geometry for placing highlight marks in the room`.

## Task 6: Shots, rays, depth hit points, `WorldLayer`

**Files:** Create `Runtime/Scan/CameraShot.cs`, `Tests/PoseHistoryTests.cs` (if `PoseHistory` is kept engine-free in Core as `Core/Highlight/PoseHistory.cs`; do that). Modify `Runtime/Scan/ScanSources.cs`, `FramePair.cs`, `QuestCameraFeed.cs`, `StillCameraFeed.cs`, `DepthLocator.cs`, `Runtime/HudRig.cs`, `PlayTests/ScanFakes.cs`, `PlayTests/RenderedCameraFeed.cs`, `PlayTests/PairModeTests.cs` (two private feeds).

**Interfaces — Produces:**

```csharp
public struct CameraShot { public Pose Head; public CameraLens Lens; public long CaptureMs; public bool FromTimestamp;
  public CaptureCamera Camera { get; }         // lens pose in world + intrinsics, for SightingMaths
  public Ray Ray(float x, float y); }          // world ray from the lens through an image point
interface ICameraFeed { ...; bool TryGetShot(Texture frame, out CameraShot shot); } // false for a texture it does not hold
public sealed class PoseHistory {              // Hud.Core, 0.5 s of samples
  public void Add(long ms, Vector3 position, Quaternion rotation);
  public bool TryAt(long ms, out Vector3 position, out Quaternion rotation); // interpolated; clamps to the ends
  public void Clear();
}
// DepthLocator
public bool TryHit(Ray worldRay, out Vector3 point);   // Distance(...) stays, now implemented on TryHit
// HudRig
public Transform WorldLayer { get; }   // scene root, identity transform, same Unity layer as ToolLayer, created with the rig, destroyed with it
public Transform Head { get; }         // if not already public; marks need the head pose each frame
```

- [ ] **Step 1: failing tests** `PoseHistoryTests`: `TryAt_InterpolatesBetweenSamples`, `TryAt_ClampsOutsideTheWindow`, `Add_DropsSamplesOlderThanHalfASecond`, `TryAt_IsFalseWhenEmpty`. Run → FAIL, implement, → PASS.
- [ ] **Step 2:** `FramePair`: store a `CameraShot` per texture instead of a `Pose` (`Swap(CameraShot)`, `bool TryShot(Texture, out CameraShot)`); keep `Head(index)` working for Scan's `Distance`.
- [ ] **Step 3:** `QuestCameraFeed`: sample the head pose into a `PoseHistory` every `Tick`. In `Acquire`, try to relate `XRCpuImage.timestamp` to the pose clock; if the first images show a plausible offset (image time within 0 to 200 ms before now and steady), take the capture pose from the history at that time and set `FromTimestamp`; otherwise use the history at `now - CameraLatencyMs` (const 30). Log which once (no pose data, no picture). Expose it as `string PoseSource` ("stamp" / "30 ms") for the dev line. Implement `TryGetShot`. `Distance` now uses `depth.TryHit` and the shot's ray.
- [ ] **Step 4:** `StillCameraFeed`, `FakeFeed`, `RenderedCameraFeed`, the two `PairModeTests` feeds: implement `TryGetShot` (identity head or the pose the test sets; a lens built from the feed's `View` with `CameraLens.From`). `FakeDetector` gets `ResultFrame`.
- [ ] **Step 5:** `HudRig.WorldLayer`. Add a PlayMode assertion to `HudSmokeTests`: `WorldLayer` exists, has no parent, identity pose, and stays put after `Rig.Recentre()` and after the head is moved.
- [ ] **Step 6:** `apps/vr/tools/test.sh` and `PlayMode` → all pass; Scan pictures unchanged.
- [ ] **Step 7:** Commit: `feat(vr): keep a capture record per camera frame and add the world layer`.

## Task 7: Tracker (Core)

Built here, before the plain-mark check, only as far as its Core tests; Stage 2's mode does not use it until Task 9. *(If the owner would rather see plain marks sooner, Task 8 and owner check 2 do not depend on this one and can go first.)*

**Files:** Create `Core/Highlight/HighlightTracker.cs`, `Core/Highlight/HighlightLooks.cs`, `Tests/HighlightTrackerTests.cs`, `Tests/HighlightLooksTests.cs`.

**Interfaces — Produces:**

```csharp
public enum HighlightLook { Living, Object }
public static class HighlightLooks {
  public static HighlightLook Of(int classId);   // COCO 0 (person) and 14..23 (bird..giraffe) are Living
  public static bool IsPerson(int classId);      // 0
}
public sealed class HighlightTrack { public int Id; public int ClassId; public HighlightLook Look; public Vector3 Position;
  public float Width, Height, Confidence; public bool Measured; public float Opacity; /* 0..1, eased */ public bool Shown; }
public struct BoxMatch { public int BoxIndex; public int TrackId; /* 0 = new thing */ }
public sealed class HighlightTracker {
  public const int MaxShown = 8; public const int PicturesToShow = 2;
  public const long MissedMs = 600, UnseenMs = 3000, FadeMs = 250; public const float AssumedMetres = 3f;
  // Step 1 of a result: decide in the picture which box is which track. Ambiguous boxes are left out.
  public void Match(IReadOnlyList<Detection> boxes, CaptureCamera cam, long captureMs, List<BoxMatch> into);
  // Step 2: the placed sightings, one per BoxMatch, same order.
  public void Observe(IReadOnlyList<BoxMatch> matches, IReadOnlyList<Sighting> sightings, CaptureCamera cam, long captureMs);
  public void Tick(long nowMs);                  // fades and expires; a result older than the newest taken is ignored in Match
  public void Clear();
  public IReadOnlyList<HighlightTrack> Tracks { get; }      // shown or fading, at most MaxShown shown
  public bool TryGet(int trackId, out HighlightTrack track);
  public Vector3 PositionAt(HighlightTrack track, long nowMs); // smoothed point; prediction goes here later
}
```

Builder's choices (spec 6): smoothing factor, the "near the box" margin (start at 15% of the box size), the depth-jump limit (start at 1.5 m between results for a measured track), the displacement margin at the cap (start at confidence + 0.1).

- [ ] **Step 1: failing tests** (each builds cameras and sightings with `SightingMaths`):
  - `SecondPicture_ShowsTheTrack` / `OnePicture_ShowsNothing`.
  - `HeadTurn_KeepsTheId`: same room point seen from a camera yawed 40 degrees.
  - `SidewaysStep_KeepsTheId`: camera moved 0.5 m sideways.
  - `CrossingPeople_DoNotSwap`: two persons 0.6 m apart at 2.5 m swap image sides over five results; each id stays with its own room path.
  - `AmbiguousBox_MatchesNothing`: one box whose centre is equally near two same-class tracks → no `BoxMatch` for it, no new track.
  - `DifferentClass_NeverMatches`.
  - `MissedInView_FadesAfter600ms`; `OutOfCameraView_HoldsFor3000msThenFades`; `AssumedTrack_UsesHalfThoseTimes`.
  - `Tick_ExpiresTracksWhenNoResultsArrive` (Review Focus 1): no `Observe` for 4 s of `Tick` → `Tracks` empty.
  - `OlderResult_IsIgnored`.
  - `NoDepth_KnownTrackKeepsItsPoint` (Review Focus 3): a measured track at 2 m gets an unmeasured sighting → position stays 2 m from the camera on the new centre ray, `Measured` stays true.
  - `DepthJump_IsRejected`: measured 2 m then 6 m → position unchanged this result.
  - `Cap_ShowsEight_LivingFirst`; `Cap_ShownTrackIsNotDroppedForASlightlyBetterNewcomer`.
  - `Opacity_EasesAndNeverSteps` (no blink: consecutive `Tick`s 14 ms apart change opacity by less than 0.1).
  - `HighlightLooksTests`: 0 → Living, person; 16 (dog) → Living, not person; 56 (chair) → Object; -1 and 80 → Object.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement; if the file passes ~350 lines, move matching into `Core/Highlight/TrackMatcher.cs`. **Step 4:** run → PASS.
- [ ] **Step 5:** Commit: `feat(vr): track highlighted things across camera pictures`.

## Task 8: Mode id, contract, registry, and a plain-mark Highlight mode

**Files:** Modify `Core/Visor/VisorModes.cs`, `Runtime/Modes/VisorModeRegistry.cs`, `packages/schema/hud-contract.json`, `packages/schema/src/contract.ts`, `Tests/VisorModeTests.cs`. Create `Runtime/Highlight/Highlighter.cs`, `HighlightMarks.cs`, `HighlightMode.cs`, `PlayTests/HighlightFakes.cs`, `PlayTests/HighlightModeTests.cs`.

**Interfaces — Produces:**

```csharp
public sealed class HighlightSources {            // in HighlightMode.cs
  public ICameraFeed Feed; public IObjectDetector Detector;
  public Func<Ray, Vector3?> Hit;                 // null = no depth anywhere
  public static HighlightSources Create(HudApp app);  // ObjectDetector(), CameraFeeds.Create(() => detector.IsIdle, depth), depth.TryHit
}
public sealed class Highlighter : IDisposable {   // no crop, describe, save or picture hooks
  public Highlighter(HudApp app, HighlightSources sources);
  public void Start(); public void Stop();        // Stop: stop fetching, hide marks, clear tracks, discard the result in flight
  public void Tick(HudTime now); public void Redraw();
  public string Problem { get; }                  // feed's or detector's
  public bool HasPicture { get; }                 // false while the camera is starting
  public DetectorSpeed Speed { get; }
}
public sealed class HighlightMarks {              // pool of flat canvases under Rig.WorldLayer
  public HighlightMarks(HudApp app);
  public void Draw(); public void Hide();
  public void Set(IReadOnlyList<HighlightTrack> tracks, Func<int, string> label, Pose head, Func<HighlightTrack, Vector3> position);
}
public sealed class HighlightMode : IVisorMode {  // Id VisorModeIds.Highlight, Name "Highlight"
  public HighlightMode(); public HighlightMode(Func<HudApp, HighlightSources> createSources);
}
```

- [ ] **Step 1: contract, all sides in this one commit.** `hud-contract.json` `visorModes.order` → `["standard", "scan", "highlight"]`; `contract.ts` `VISOR_MODE_IDS` likewise; `VisorModeIds.Highlight = "highlight"`; registry returns `{ StandardMode, ScanMode, HighlightMode }`; `VisorModeTests.Ids_HaveStableValues` gains the new id. Run `grep -rn "visorMode" apps/android packages apps/desktop` and update anything else that lists the ids. Expected failing first: C# `HudContractTests.VisorModes_OrderAndDefaultMatch` until the registry line lands.
- [ ] **Step 2:** `HighlightFakes`: a `RoomFeed : ICameraFeed` whose head pose the test sets and which records a `CameraShot` per frame with a timestamp, and a `RoomDetector : IObjectDetector` that holds a list of room targets (point, size, class), projects them through the shot of the frame it was given, and publishes the result only after a set number of ticks (a late result). `Hit` returns the target's own point when the ray passes within its size, else null; a switch turns depth off.
- [ ] **Step 3: failing PlayMode tests** `HighlightModeTests` (plain marks, no tracker yet):
  - `Mark_LandsOnTheTargetsProjection`: target at (0.4, 0.1, 2.0) m; the mark's canvas position is within 2 cm of it and it faces the head.
  - `Mark_StaysPutWhenTheHeadTurnsBeforeTheNextResult`: turn the head 30 degrees while the detector is mid-result; the mark's world position is unchanged.
  - `EmptyResult_ShowsNoMarks`; `CameraProblem_ShowsOneStatusLine` (picture `highlight-message.png`).
  - `Exit_LeavesNoNodes` (nothing under `ToolLayer` or `WorldLayer`; `Exit` twice is safe).
- [ ] **Step 4:** Implement. `Highlighter.Tick`: `Feed.Tick`; `Detector.Tick(Feed.Frame)` when ready; on a new `ResultId`, `Feed.TryGetShot(Detector.ResultFrame, out shot)` (skip the result if false), take the 8 best boxes (living first, then confidence), for each cast three rays (centre; (x ± w/6, y − h/4)), take the median hit by distance, build a `Sighting` (`Size` from the hit, or `OnRay(..., 3 m)` and `Measured = false`), drop `IsOwnBody` ones. In this stage the sightings go straight to `HighlightMarks` as one mark each. `HighlightMarks`: each mark is a `Canvas` (world space, no raycaster) under `WorldLayer`, positioned at the point, `rotation = LookRotation(point - head.position, Vector3.up)`, `localScale = CanvasScale(d, Ui.MetresPerUnit)`, `sizeDelta = CanvasUnits(width|height, ...)`, `Ui.Brackets(rect, arm)` with `arm = Theme.ControlHeight * 0.5`, and a `TextStyle.Small` label above ("PERSON  2.4 m"; no distance when not measured). Not drawn nearer than 0.5 m or behind the head. `HighlightMode` follows `ScanMode`'s lifecycle shape (spec 5.6) and draws the status line and the dev speed line (`DetectorSpeedLine` from Task 4, with `Feed`'s `PoseSource` when it has one).
- [ ] **Step 5:** `pnpm typecheck && pnpm test`; `apps/vr/tools/test.sh`; `apps/vr/tools/test.sh PlayMode`; look at `Logs/shots/highlight.png` and `highlight-message.png` (add them to the shot list the way `scan-lock.png` is taken).
- [ ] **Step 6:** Commit: `feat(vr): add the Highlight mode with room-pinned marks`.

### Owner check 2 (gate)

- [ ] Ask before building and deploying. Checklist: marks on a still object at about 0.5, 1, 2 and 4 m, through each eye in turn; turn the head quickly and see whether a mark stays on its object; a walking person (how far the mark trails); the dev line's pose source ("stamp" or "30 ms"); scene permission refused (marks still appear, without distances); results/s and missed frames in this mode.
- [ ] Placement off → fix in Task 6 code before going on (first suspects: lens pose, `CameraLatencyMs`). Walking lag not acceptable → owner decides whether to bring option C forward (a new task behind `PositionAt`).

---

# Stage 3 — Tracker in the mode, looks, fades

## Task 9: Wire the tracker and the two looks

**Files:** Modify `Runtime/Highlight/Highlighter.cs`, `HighlightMarks.cs`. Extend `PlayTests/HighlightModeTests.cs`.

**Consumes:** Task 7's `HighlightTracker`, `HighlightLooks`; Task 5's `IsOwnBody`.

- [ ] **Step 1: failing PlayMode tests:**
  - `Mark_AppearsOnTheSecondPicture`.
  - `Mark_StaysOnTheTargetAfterAHeadTurnAndASidewaysStep` (picture `highlight-turned.png`).
  - `LivingAndObject_DifferInColourAndLineWeight`: the person mark's bracket images use `ui.LiveColor` and a thicker line than the chair's.
  - `NoDepth_NewThingIsAssumedAndShowsNoDistance` (Review Focus 3).
  - `OwnHand_IsNotMarked`: a person target at 0.3 m gets no mark.
  - `MoreThanEight_ShowsEight`.
  - `TrackingOriginChange_ClearsTheMarks`.
- [ ] **Step 2:** `Highlighter.Tick` per result: `tracker.Match(boxes, shot.Camera, shot.CaptureMs, matches)`; depth only for the matched and new boxes (still at most 8 x 3 rays); for an unmatched-depth known track pass `Measured = false` and let the tracker keep its point; `tracker.Observe(...)`. Every frame: `tracker.Tick(now)`, then `marks.Set(tracker.Tracks, detector.Label, head, t => tracker.PositionAt(t, now))`. Clear tracks on `XROrigin.TrackablesParentTransformChanged` / `XRInputSubsystem.trackingOriginUpdated` and when head tracking is lost (use whichever the rig already exposes; find it in `HudRig.FindHead`).
- [ ] **Step 3:** `HighlightMarks`: pool of `HighlightTracker.MaxShown` canvases keyed by track id; `CanvasGroup.alpha = track.Opacity`; `Ui.Brackets(rect, arm, live: look == Living)`; line weight from `Theme.StrokeWidth` (x1.5 for Living); apparent size constant because the canvas scale follows distance.
- [ ] **Step 4:** tests + pictures (`highlight.png`, `highlight-turned.png`). Check the pictures: brackets hug the blocks, labels readable, two looks distinguishable.
- [ ] **Step 5:** Commit: `feat(vr): follow highlighted things with the tracker and give people their own look`.

## Task 10: Lifecycle hardening

**Files:** Extend `PlayTests/HighlightModeTests.cs`; modify `Highlighter.cs` / `HighlightMode.cs` as the tests require.

- [ ] **Step 1: tests:**
  - `SuspendDuringResult_DiscardsIt` (Review Focus 2): suspend while `RoomDetector` is mid-result, move the target, resume; no mark at the old place, and a mark needs two new pictures.
  - `Suspended_DrawsNothing`.
  - `Rebuild_RedrawsInTheNewTheme` (switch theme mid-mode; marks come back with the new colours; no `Ui` reference kept).
  - `FastSwitching_LeavesNoNodes` (Review Focus 5): Scan → Highlight → Scan → Highlight within consecutive frames; no stray nodes; neither detector reports a `Problem`.
  - `ExitAndReenter_StartsClean`.
- [ ] **Step 2:** fix what fails. **Step 3:** full `test.sh` + `PlayMode` + `pnpm typecheck && pnpm test`.
- [ ] **Step 4:** Commit: `test(vr): cover suspending, rebuilding and fast switching in Highlight mode`.

---

# Stage 4 — Documents, review, hand-over

## Task 11: Documents and checklist

- [ ] `apps/vr/CLAUDE.md`: `WorldLayer` and the rule "room-pinned marks go under `WorldLayer`"; the `Core/Highlight/` and `Runtime/Highlight/` folders; the three new pictures in the shot list; `tools/export-detector.sh`; `DetectorModel.Shared` and `DetectorBudget.Shared` as the two places to change the model and the work limit.
- [ ] `PRD.md` §8 build-phase note: what is implemented, test counts, and the plain statement of what has **not** been tested on a headset (spec 5.8 last bullet), as the Scan note does.
- [ ] Commit: `docs(vr): record the Highlight mode`.

## Task 12: Quality review and owner check 3

- [ ] Three `feature-dev:code-reviewer` subagents in parallel (Sonnet): simplicity / DRY; bugs / correctness; project conventions. Give them the diff range, not conclusions. Present findings to the owner and fix what they choose.
- [ ] **Owner check 3:** the finished mode on the headset: people vs objects at a glance; fade in and out with no blink; own hands unmarked; up to 8 marks; comfort over a few minutes; 72 Hz held.
- [ ] Wrap-up per commit-checkpoints: `git log --oneline c740bb2..HEAD`, count against the range (this plan lands about 12 commits, above the medium 3 to 5+, because each stage gate needs its own checkpoint), then ask the owner about pushing and a pull request.

---

## Verification

- `pnpm typecheck && pnpm test` — contract test proves TypeScript matches `hud-contract.json`.
- `apps/vr/tools/test.sh` — EditMode: `DetectorModelTests`, `DetectorSpeedTests`, `SightingMathsTests`, `PoseHistoryTests`, `HighlightTrackerTests`, `HighlightLooksTests`, `HudContractTests`, `VisorModeTests`.
- `apps/vr/tools/test.sh PlayMode` — `DetectorReferenceTests` (CPU and GPU compute), existing Scan tests on the new model, `HighlightModeTests`; then look at `Logs/shots/highlight.png`, `highlight-turned.png`, `highlight-message.png`, `scan-lock.png`.
- Headset: the three owner checks. Speed, mark placement through both lenses, depth on people, the camera/pose clock relation, walking lag and comfort can only be judged there; the plan claims none of them until the owner reports.

## Execution

Subagent-driven, with the lead doing Tasks 0 and 2 and every Unity run. Tasks run one at a time in this order: 1, 2, 3, 4, owner check 1, 5, 6, 8, owner check 2, 7, 9, 10, 11, 12. Sonnet workers; Haiku for Tasks 1 and 11. Fresh reviewer per task before the next starts.
