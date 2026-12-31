# Highlight mode: design

Date: 2026-12-31. Status: draft for owner approval. Reviewed by a builder check and an adversarial review by Codex; what they changed is in section 7.
Research behind it: `reports/Quest 3 real object highlighting.md`.

## 1. Intent

The wearer switches the visor into a **Highlight mode** and every person and everyday object the headset recognises gets a bracketed box with a short label, in the manner of fused thermal / night-vision goggles that mark targets over an otherwise normal view. Nothing is aimed or pressed.

The owner wants this as its own mode first. The part that finds, follows and marks things must be reusable, so that Scan mode can later use it to mark scannable items.

## 2. Goals, non-goals, anti-goals

**Goals**

- A third visor mode, `highlight`, cycled with left Y after Standard and Scan.
- A box stays on its target when the wearer turns their head: boxes are pinned in the room, not on the screen.
- People (and animals) read differently from objects at a glance.
- The detector is an Ultralytics YOLO model (owner's decision), shared with Scan.
- The finding-and-marking part is separate from the mode, so another mode can use it.
- Speed on the headset is made visible, because nobody has measured it.

**Non-goals (this version)**

- Exact-shape (silhouette) highlighting. Later, by swapping in the segmentation version of the same model.
- Motion prediction for walking people (option C). The tracker is shaped so it can be added.
- A tint over the whole room (night-vision or thermal wash). Needs platform work outside this feature.
- Scan mode adopting the highlighter. Scan keeps its own overlay for now.
- A settings page, per-class filters, or any PC / phone companion surface.
- Renaming or moving the shared camera and detector code out of `Scan/`.

**Anti-goals**

- Boxes that slide off their targets on a head turn.
- Any picture of a person or room being stored, sent or logged by this mode.
- Identifying who a person is. The mode says "person", never more.
- A frame rate below 72 Hz while the mode is on.
- Blinking, flashing or constantly pulsing marks (comfort rules in `apps/vr/CLAUDE.md`).

## 3. Constraints

- `apps/vr/CLAUDE.md` rules apply: HUD built from code, logic in `Hud.Core` with tests, colours and sizes from `ThemeTokens` through `Ui`, files under about 300 to 400 lines, C# 9, no post-processing, no new shader keywords, a mode leaves nothing behind on `Exit` and draws nothing while suspended.
- One Unity process at a time on the development machine; no headset preview. Each stage ends with a checklist for the owner.
- The passthrough camera sees less than the wearer does (default 1280x960, narrower than the view), with 20 to 40 ms capture latency. Things outside the camera's view cannot be highlighted.
- Environment depth loses accuracy beyond about 4 m and on thin or shiny things, and needs the scene permission.
- Inference runs on the main thread through `com.unity.ai.inference` 2.6.1, sliced over frames. There is no NPU path.
- The visor mode list is in `packages/schema/hud-contract.json` (`visorModes.order`); TypeScript, C# and Kotlin each check against it.
- Ultralytics models are AGPL-3.0. The owner has decided this is not a blocker at this stage. The repo's licence notices must say which file is under which licence.

## 4. Approaches

**A. Boxes fixed to the screen.** Reuse Scan's bracket drawing on the head-locked tool layer and mark every detection. Smallest job. Rejected: at a few results a second a head turn puts a box tens of degrees off its target, and a box drawn 1 m away around a thing 3 m away is seen double.

**B. Boxes pinned in the room. Chosen by the owner.** Each detection becomes a point in the room, from the head pose when the picture was taken and a depth reading. A small tracker keeps one mark per thing and smooths it. Each mark is drawn in the room at the thing's own distance. Head turns cost nothing; a walking person's box trails until the next result.

**C. B plus motion prediction.** The tracker also estimates each thing's velocity and moves the mark ahead between results. Better for walking people, but needs tuning on the headset. Deferred until B has been seen in use.

**Model.** The owner chose Ultralytics YOLO. This version uses **YOLO11n (boxes only) at 416x416**: one community project measured about 96 ms per result for it on a Quest 3, and it has been shown to load in Unity's inference package. YOLO26n was considered and left for later: no report of it loading in the package was found. The segmentation version (`yolo11n-seg`) is the later path to exact shapes.

## 5. Design

### 5.1 What the wearer sees

```
        ┌─            ─┐
          PERSON  2.4 m                    ┌─      ─┐
                                             CHAIR
        └─            ─┘                   └─      ─┘
   (people: warm theme colour)        (objects: neutral theme colour, thinner)
```

- Corner brackets around each tracked thing, with its class name above, and its distance in metres when depth gives one.
- Two looks: **living** (person and the animal classes) and **object** (everything else). They differ in colour and in line weight, so colour is not the only cue. Colours come from the theme's tokens, not fixed values. (The owner was told "amber for people, cooler white for objects"; using the theme's warm and neutral tokens is my call, because the project forbids hard-coded colours. In most themes this gives that result.)
- A mark fades in once the thing has been seen in two separate camera pictures, holds while it keeps being seen, and fades out shortly after it stops being seen. No blinking.
- The wearer's own hands and arms are not marked: a "person" nearer than 0.5 m is ignored, and so is one with no distance reading whose box touches the bottom edge of the picture (my call).
- At most 8 marks at once: living things before objects, then best confidence. A mark already showing is not dropped for a newcomer that is only slightly better.
- Bracket line weight and label size keep the same apparent size at any distance. Label text is never smaller than `TextStyle.Small`.
- While the camera is starting, refused or broken, one status line shows on the tool layer, as in Scan.
- In development builds only, a small line shows results per second and the age of the latest result, frame time and missed frames, so the owner can read the speed in the headset.

### 5.2 Parts

**Core (plain C#, with EditMode tests)**

- `Core/Highlight/Sighting.cs`: one detection placed in the room: class, confidence, position in metres, width and height in metres, whether the distance was measured or assumed, and the capture time.
- `Core/Highlight/SightingMaths.cs`: the geometry in 5.4, on plain vectors: a box's corner rays and a target point give a size; a room point and a capture camera give an image point; a size and a head distance give a canvas scale and rectangle.
- `Core/Highlight/HighlightTracker.cs`: described in 5.5.
- `Core/Highlight/HighlightLooks.cs`: class id to look group (living or object).
- `VisorModeIds.Highlight = "highlight"`.
- No new decoder: `DetectionDecoder.Decode` already reads the Ultralytics layout (`channelsFirst: true`, 4 box values then one score per class). The YOLOX expand step is skipped for this model.

**Runtime**

- `Runtime/Highlight/Highlighter.cs`: the reusable part. Given a camera feed and a detector, it ticks them, turns each new result into sightings, feeds the tracker and drives the marks. Has `Start`, `Stop`, `Tick`, `Redraw`, `Dispose`, a `Problem` string and the speed figures. A mode owns one. It has no crop, describe, save or picture-logging hooks.
- `Runtime/Highlight/HighlightMarks.cs`: draws the marks: a small pool of flat canvases under `HudRig.WorldLayer` (5.4), one per track, ray-casting off, built with `HudApp.FlatUi` and the existing `Ui.Brackets` element. `ScanOverlay` is left alone.
- `Runtime/Highlight/HighlightMode.cs`: the `IVisorMode`. Wires a `Highlighter` from `HighlightSources.Create` (tests pass fakes, as `ScanSources` does), shows the status line, and does nothing else. One line in `VisorModeRegistry`.

### 5.3 Detector swap

- New model file `Resources/hud/scan/detector-yolo11n.onnx`, exported from Ultralytics `yolo11n.pt`: `imgsz=416`, `opset=15`, `simplify=True`, `dynamic=False`, `nms=False`, FP32. `apps/vr/tools/export-detector.sh` pins the Ultralytics version and runs in a Python virtual environment outside the repo. It asserts the output shape (1 x 84 x 3549) and class order, and writes the boxes Python finds in the test photo to a small reference file.
- `ObjectDetector` takes a model description: resource name, input size, pixel scale, channel order, class count, output layout. YOLOX-Tiny is one description; YOLO11n is a second (RGB, 0..1, channels first, no expand step). The frame is still letterboxed into the top-left of the square with grey 114, so the mapping from boxes back to the picture does not change. The compiled model cache is keyed by description, since today's single static would hand the first model loaded to every later detector. `labels.txt` is unchanged (same 80 classes, same order).
- One constant picks the model both modes use, set to YOLO11n. `detector.onnx` (YOLOX-Tiny) and `YoloxHead` stay until the owner has confirmed YOLO11n on the headset; removing them is a follow-up. Going back to YOLOX-Tiny is the owner's decision, not the builder's, because the owner asked for the Ultralytics model.
- `ObjectDetector`'s per-frame work limit (now 12 layers or 2 ms) becomes a parameter with **one shared value for both modes**, tuned on the headset (my call: it keeps Scan from getting slower with the deeper model, and means the first speed check measures the setting Highlight will use).
- The model file lands in the same commit as its licence and source notice under `Assets/Hud/Licenses/`.
- Each mode still makes and owns its own feed and detector on entry, as Scan does now; the mode host exits one mode before entering the next, so they never run together.

### 5.4 Placing a mark in the room

Positions are kept in Unity world space, which is where the camera transform and depth hits already are. The tracks are cleared when the headset reports a new tracking origin (a system recentre) or tracking is lost.

1. **Frame record.** Each camera frame is stored with the head pose it was taken from, its timestamp and the lens. The feed keeps about half a second of head poses, sampled every frame. The capture pose is the pose at the picture's own timestamp when the camera and pose clocks can be related on the headset; otherwise it is the pose `CameraLatencyMs` before the picture was fetched (one constant, starting at 30 ms). Which of the two is in use is logged once and shown on the development line. Whether the clocks can be related is unknown until tried on a headset.
2. **Each result belongs to its frame.** The detector reports which frame a result is for, and the highlighter takes the pose and lens from that frame's record, not from "the latest".
3. **Rays.** `ICameraFeed` gains one method: for a frame record and an image point, the world ray from the lens (lens offset and rotation applied once, from `CameraLens.HeadDirection`, which keeps roll). `StillCameraFeed` and the test feeds answer from a pose the test sets.
4. **Depth.** `DepthLocator` returns the hit point, not a distance from the head (today the distance is head-to-hit but would be applied along a ray that starts at the lens). Only the candidates that can become marks are cast (at most 8), three rays each: the box centre and two points in the upper middle of the box. The median hit is used. A hit that jumps implausibly from the track's last point is rejected. This is read when the result arrives, not when the picture was taken, so a person who has stepped aside can get the wall's distance for one result; accepted for this version.
5. **No depth.** A matched track keeps its last measured point, moved onto the new centre ray at the same distance from the capture camera. A new thing with no depth is placed 3 m along its ray, flagged as assumed, shows no distance, and fades sooner. With an assumed distance the mark is right for head turns but drifts when the wearer walks.
6. **Size.** The four corner rays of the box are cut by the plane through the target point that faces the capture camera; the mark's width and height in metres are the bounds of those four points.
7. **Drawing.** `HudRig.WorldLayer` is a node at the scene root with no rotation or scale, not under the head or the moving rig. Each mark's canvas sits at the track's point, faces the head with world up, and has scale `d x Ui.MetresPerUnit`, where `d` is its distance from the head; canvas units then mean what they do on the tool layer. The bracket rectangle is `widthMetres / (d x Ui.MetresPerUnit)` wide, likewise for height. Marks nearer than 0.5 m or behind the head are not drawn.
8. **Each frame** the marks are re-posed from the tracks and the current head position, and the tracker's clock is advanced.

### 5.5 The tracker

- **Matching happens in the picture, before anything is placed.** Each track's room point is projected into the capture camera of the new result, and compared there with the new boxes: same look group and class, and the projected point inside or near the box. Matches are one-to-one, best first; a box that could belong to two tracks equally goes to neither and starts nothing. Only then are depth and size resolved (5.4).
- **Time.** `Observe(sightings, captureMs)` takes a result; `Tick(nowMs)` runs every frame and is what fades and expires tracks, so a stalled detector cannot leave marks up. A result older than the newest one already taken is ignored.
- **Appearing.** A track shows after matches from two different pictures.
- **Disappearing.** A track that should be in the camera's view but was not found fades after about 600 ms. A track outside the camera's narrower view cannot be checked; it holds for up to 3 s, then fades. Assumed-distance tracks use half those times.
- **Cap.** 8 tracks shown, ordered as in 5.1, with a margin before a shown track is displaced.
- **Later.** `PositionAt(nowMs)` returns the smoothed point; prediction (option C) goes behind it.

### 5.6 Lifecycle

- `Enter` builds the parts and stays suspended. `SetSuspended(false)` starts the camera; `true` stops fetching, hides every mark, clears the tracks and discards any result still in flight, so only pictures taken after resuming are used. `Exit` disposes the feed and detector and removes the mode's nodes from `ToolLayer` and `WorldLayer`; calling it twice is safe.
- As in Scan, suspending leaves the camera open (closing it restarts passthrough, which may flash) and `Exit` closes it.
- `Redraw` rebuilds the marks with the current `FlatUi` and theme; it keeps no `Ui` reference.
- Permissions are the ones Scan asks for (camera, scene for depth). Without the scene permission the mode works with assumed distances.

### 5.7 Shared list and documents

- `hud-contract.json` `visorModes.order` becomes `["standard", "scan", "highlight"]`. This, the registry line, `VisorModeIds`, and the TypeScript and Kotlin sides with their tests land in one commit.
- `PRD.md` section 6.7 gains the Highlight mode and section 8 its privacy line, before the feature code; `apps/vr/CLAUDE.md` gains `WorldLayer`, the `Highlight/` folders, the new pictures and the rule that room-pinned marks go under `WorldLayer`.

### 5.8 Tests

- **EditMode:** `SightingMaths` (corner rays to size, off-axis and wide boxes, room point to image point and back, canvas scale); `HighlightTracker` (same thing keeps its id across a head turn and a sideways step, two people crossing do not swap, an ambiguous box matches nothing, two-picture rule, in-view and out-of-view fading, stalled detector, old result ignored, cap with margin); look groups; decoding a hand-built Ultralytics output through `DetectionDecoder`; the contract test.
- **Detector:** the YOLO11n boxes for the test photo match the Python reference file within a tolerance, on the CPU and GPU backends. This catches shifted boxes and wrong preprocessing, which "found a person" would not.
- **Scene tests** (fakes through `HighlightSources`): a fake target at a known place in the room, with timestamped frames and results that arrive late; the mark lands on the target's known projection, and stays there after the head is turned and after it is moved sideways; empty results; no depth; suspend during a result in flight; rebuild; exit and re-entry leave no nodes; fast Scan to Highlight to Scan switching. Pictures: `highlight.png`, `highlight-turned.png`, `highlight-message.png`, looked at after each UI change.
- **Only a headset can show** (nothing below is settled): results per second, frame time and missed frames, unplugged and after warming up; whether the camera and pose clocks can be related; whether marks sit on things through both lenses at 0.5, 1, 2 and 4 m; depth on people; behaviour with the scene permission refused; how far a mark trails a walking person; comfort.

### 5.9 Order of work

1. `PRD.md` section; detector model description, YOLO11n file with its notice, reference-box test, shared work limit, development speed line. **Owner check 1 (in Scan):** results per second and frame time at two or three work limits. Proposed pass mark, the owner's to change: at least 4 results a second with no missed frames at 72 Hz. If it fails: try a 320 input; then the owner decides between YOLOX-Tiny and a slower Highlight.
2. Frame records, rays, depth hit points, `WorldLayer`, and one plain mark per detection with no tracker, behind the new mode id (contract and registry land here). **Owner check 2:** a mark on a still object and on a walking person, through both lenses. This is where placement and lag are judged, before the tracker is built on them. If the lag on a walking person is not acceptable, prediction (option C) is brought forward.
3. Tracker, looks, fades, cap, hand filter; scene tests and pictures.
4. `apps/vr/CLAUDE.md`, headset checklist. **Owner check 3:** the finished mode.

## 6. Left to the builder

- Smoothing constants, the "near the box" margin for matching, the depth-jump limit, the displacement margin at the cap, and fade times, starting from the figures above.
- Whether the pool is one canvas per mark or fewer, as long as each mark sits at its own distance.
- Which theme tokens are the "warm" and "neutral" ones for the two looks.
- How a frame is identified between the feed and the detector (the texture reference the detector already tracks, or a sequence number).
- The name of the model description type.

## 7. What the reviews changed

From the builder check:

- One shared per-frame work limit for both modes, and a pass mark for the first speed check (5.3, 5.9).
- Frame time and missed frames on the development line (5.1).
- The wearer's own hands and arms are not marked (5.1).

From Codex's adversarial review:

- Depth gives a hit point, not a head distance applied along a lens ray (5.4.4).
- The capture pose comes from the picture's timestamp where possible, and each result is tied to its own frame record (5.4.1, 5.4.2).
- Matching is done in the capture picture, one-to-one, before placement, replacing a loose 10 degree angle test that would have swapped people standing close together (5.5).
- The tracker has its own per-frame clock, and separate rules for "missed in view" and "out of the camera's view" (5.5).
- With no depth, a known track keeps its room point; assumed marks expire sooner (5.4.5).
- Size from corner rays, and the canvas rectangle formula written out (5.4.6, 5.4.7).
- Positions in Unity world space with the mark root at the scene root; cleared on a tracking-origin change (5.4).
- Depth rays capped (5.4.4).
- The compiled model cache keyed by model (5.3).
- A reference-box test for the exported model (5.3, 5.8).
- Scene tests use a fixed room target with known projections and late results (5.8).
- No new decoder file and no change to `ScanOverlay`: `DetectionDecoder` and `Ui.Brackets` already do those jobs (5.2).
- An early headset check of placement and walking lag before the tracker is built (5.9).
- The model's licence notice lands with the model; the contract, registry and all three language sides land together (5.3, 5.7).

Not taken from Codex: its first three findings said the existing sources do not compile against each other. They do (the Scan work passes its tests); those findings quoted identical names as mismatches. It also suggested keeping YOLOX-Tiny as Scan's model through the first check; the owner asked for the Ultralytics model, and going back is one constant.
