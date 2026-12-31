# Scan Visor and visor modes: design

Date: 2026-12-29 · Status: approved by the owner as a plan; not yet run on a headset

## Intent

The wearer can switch the visor into a **Scan mode**, look at a real object, hold the trigger to scan it, and read what it is. A scan can be saved to a **catalog** and looked up later. The mechanic (lock, scan, readout, logbook) follows the scan visors of first-person adventure games; the look, names, text and sounds are original (PRD §3 anti-goals).

Scan is the first of several **visor modes**. Later modes (a thermal-style look, a night-vision-style look) must be addable as one file plus one registry line.

## Goals

- A visor mode system with two modes: Standard (today's HUD) and Scan.
- On-device object detection from the passthrough camera, working with no network.
- Optional deeper description from an OpenAI-compatible server the owner runs (Unsloth Studio on a homelab), set up in the headset's settings.
- A catalog of saved scans with a picture, kept on the headset.
- Everything testable without a headset through a still-photo camera feed, with pictures in `Logs/shots/`.

## Non-goals (this version)

- Recognising an object that was scanned before.
- Reading text or barcodes.
- Thermal and night looks. Unity cannot restyle the passthrough layer, and there is no thermal sensor; those modes will draw the camera image through a shader.
- Brackets pinned to objects in the room. Brackets are drawn in a flat head-locked layer from the camera angle.
- Hand tracking or voice.

## Anti-goals

- Camera or detector running when Scan mode is off.
- A camera image leaving the headset to anywhere but the server the owner typed in.
- Game art, logos, fonts, text or sounds.
- A mode system so abstract that adding a mode touches many files.

## Constraints and research

- **Camera frames:** OpenXR: Meta 2.5.1 (installed) supports AR Foundation image capture, CPU and GPU, after "Camera Image Support" is enabled on the *Meta Quest: Camera (Passthrough)* OpenXR feature. CPU capture needs Android API 32 (project min is 34). Horizon OS v74 or later. Permission `horizonos.permission.HEADSET_CAMERA`, asked at run time. Default 1280x960, narrower than the view; 20 to 40 ms latency. No simulator support. The package opens and closes the camera only by restarting passthrough, and once the permission is granted it would open the camera at launch unless the app clears the setting before the scene loads.
- **Detector:** Sentis (`com.unity.ai.inference` 2.6.1). No NPU on Quest; inference runs on the main thread and must be sliced over frames. The model is **YOLOX-Tiny** (Apache-2.0, official ONNX release, 20 MB, 80 everyday classes, 416x416 input), so the repo stays MIT. YOLOX-Nano (3.7 MB) has the same shapes and is a drop-in fallback. The YOLOv9t file in Meta's sample is labelled MIT, but its node names and metadata match the GPL-3.0 YOLOv9 exporter, so it is not used. Speed on the headset is unmeasured; the target is two or more detections a second at 72 Hz.
- **Position in the room:** `ARRaycastManager` ray casts against the depth sensor (trackable type Depth). They need the `com.oculus.permission.USE_SCENE` run-time permission.
- **Server:** Unsloth Studio serves `/v1/chat/completions` (default port 8888) with `Authorization: Bearer <key>`, base64 `image_url` parts and `response_format` JSON schema. It needs `-H 0.0.0.0` and a multimodal model loaded. A LAN server is plain HTTP, so the app allows cleartext, but only to local IP addresses.
- **Project rules** (CLAUDE.md): HUD built from code; logic in `Hud.Core` with tests; one source of truth each; files under 300 to 400 lines; C# 9; no long coroutines on `HudApp`; the centre layer is built with `HudApp.FlatUi`.

## Approaches considered

1. **On-device detector only.** Private and offline, but only 80 labels and no description.
2. **Server model only.** Rich descriptions, but useless without the homelab and slow to lock on.
3. **Detector first, server optional (chosen by the owner).** The detector finds and locks targets every time; the server, when set up, adds a name, category and description to the readout.

For camera access, Meta's own SDK (MRUK `PassthroughCameraAccess`) was rejected: the installed open packages already provide frames, and PRD §5 chose to avoid the Meta XR SDK.

## How it behaves

- **Left Y** cycles the visor mode. The mode's name shows as a notice. The app always starts in Standard.
- In Scan mode a reticle sits in the centre. Detected objects get thin brackets. The object under the reticle (or nearest to it) is **locked**: its bracket brightens and its label shows.
- **Holding the right trigger** on a locked target fills a scan bar (about 1.5 s). Letting go or losing the lock resets it.
- When the bar fills, a **readout** appears: label, confidence, distance if known, and, if a server is set, "Analysing…" replaced by name, category, summary and a few detail lines, or a one-line reason it failed.
- The readout has **Save**, **Catalog** and **Dismiss**, pressed with the ray.
- **Catalog** lists saved scans, newest first, with picture, name and date; an entry opens to its full text and can be deleted.
- Edit mode and emergency alerts suspend the mode's overlay and stop frames being fetched. The camera itself closes when the wearer leaves Scan mode, because closing it restarts passthrough and may flash (developer's call, open to review).
- If the camera permission is refused or the camera is unavailable, Scan mode says so in the centre and does nothing else.

## Code design

### `Hud.Core` (plain C#, tested)

`Core/Visor/VisorModes.cs`
- `VisorModeIds`: `Standard = "standard"`, `Scan = "scan"`.
- `VisorModeRules.Next(IReadOnlyList<string> ids, string current)`: next id, wrapping; unknown current gives the first.
- `VisorModeRules.Suspended(bool editing, bool alerting)`.

`Core/Scan/Detection.cs`
- `struct Detection { int ClassId; float Confidence; float X, Y, Width, Height; }`: centre and size, normalised 0..1 in the camera image, y down. Helpers: `Area`, `Contains(x, y)`, `static float Iou(a, b)`.

`Core/Scan/DetectionDecoder.cs`
- `Decode(float[] data, int boxCount, int classCount, bool channelsFirst, float inputWidth, float inputHeight, float minConfidence, List<Detection> into)`: the common YOLO head layout (`cx, cy, w, h` in input pixels followed by class scores).
- `NonMaxSuppress(List<Detection> detections, float iouThreshold, int maxResults)`: in place, per class.

`Core/Scan/TargetLock.cs`
- `TargetPicker.Pick(IReadOnlyList<Detection>, float reticleX, float reticleY, float maxDistance)`: index of the smallest box containing the reticle, else the nearest centre within `maxDistance`, else -1.
- `TargetLock`: `Update(IReadOnlyList<Detection>, float reticleX, float reticleY, long nowMs)`, `HasTarget`, `Target` (smoothed), `Clear()`. Keeps the same object (same class, overlapping box) and holds a lost lock for a short grace time.

`Core/Scan/ScanSession.cs`
- `enum ScanPhase { Searching, Locked, Scanning, Complete }`.
- `ScanSession(long scanDurationMs)`: `Tick(bool hasTarget, bool triggerHeld, long nowMs)`, `Phase`, `Progress` (0..1), `Dismiss()`. `Complete` stays until dismissed. A trigger already held when a target locks does not start a scan until it is released and pressed again.

`Core/Scan/ScanResult.cs`
- `enum DescribeStatus { None, Pending, Done, Failed }`.
- `ScanDescription { string Name, Category, Summary; List<string> Details; }`.
- `ScanResult { string Label; float Confidence; float DistanceMetres (0 = unknown); DescribeStatus Status; ScanDescription Description; string Error; }`.
- `ScanFormat`: wearer-facing strings (confidence as a percentage, distance, the title to show).

`Core/Scan/ScanCatalog.cs`
- `ScanEntry { string Id; long SavedUtcMs; string Label; float Confidence; float DistanceMetres; ScanDescription Description; string ImageFile; }` with a `Title` helper.
- `ScanCatalog { int Version; List<ScanEntry> Entries; }`: `Add(ScanResult, string id, long nowUtcMs, string imageFile)` (newest first, capped at `MaxEntries = 200`, returns entries dropped), `Remove(id)`, `Find(id)`, `Normalise()`.
- `ScanCatalogStore(string directory)`: `Load()`, `Save(catalog)`, `WriteImage(id, byte[] jpeg)` returning the file name, `ImagePath(entry)`, `DeleteImage(entry)`. Index is `catalog.json`; an unreadable index is kept as `.bad`, like `state.json`.

`Core/Scan/DescriberApi.cs`
- `ScanSettings { bool ServerEnabled; string ServerUrl; string Model = "default"; }` with `Normalise()` and `IsConfigured`. Added to `AppState` as `Scan`.
- `ScanSecrets { string ApiKey; }`, stored in its own file, never in `state.json`.
- `DescriberApi.Endpoint(string serverUrl)`: accepts `host:port`, with or without scheme, trailing slash or `/v1`; returns the chat completions URL or null.
- `DescriberApi.BuildRequest(string model, string jpegBase64, string detectorLabel)`: JSON body with the image, a short instruction, and a JSON schema for `ScanDescription`.
- `DescriberApi.TryParseResponse(string body, out ScanDescription, out string error)`: reads the message content (tolerating code fences), and turns an error body into a short reason.

### `Hud.Runtime`

`Runtime/Modes/`
- `IVisorMode { string Id; string Name; void Enter(HudApp app); void Exit(); void Tick(HudTime now); void Redraw(); void SetSuspended(bool suspended); }`. `Redraw` runs after every `HudApp.Rebuild`, since `FlatUi` is replaced.
- `VisorModeRegistry`: the single list of modes, one line each. `StandardMode` does nothing.
- `VisorModeHost`: owned by `HudApp` (`app.Modes`). `Current`, `Next()`, `Set(id)`, `Tick(now)`; applies `VisorModeRules.Suspended`; announces the mode with `Alerts.Notify`.
- `HudInput` gains `NextModePressed` (left Y, keyboard `M`) and `ScanHeld` (right trigger, keyboard space).

`Runtime/Scan/`
- `ICameraFeed`: start, stop, status for the wearer, latest frame as a texture with its field of view. `QuestCameraFeed` (AR Foundation) and `StillCameraFeed` (a shipped test photo; used in the editor and in scene tests).
- `ObjectDetector`: Sentis worker, sliced over frames, feeding `DetectionDecoder`. Model and `labels.txt` live in `Resources/hud/scan/`. The output is read with `ReadbackAndCloneAsync`, and a failed pass is dropped and the next frame tried; the detector stops after 3 failures in a row.
- `DepthLocator`: depth ray cast for the locked target's distance.
- `ScanMode : IVisorMode`: wires feed, detector, `TargetLock` and `ScanSession`; owns no logic of its own beyond that.
- `ScanOverlay`: reticle, brackets, scan bar, status line. `ScanReadout`: the result panel. `CatalogPanel`: the logbook. Opaque plates only through `Ui.Dialog`; colours, fonts and timings from `ThemeTokens`.
- `DescriberService : IHudService`: posts the crop with `UnityWebRequest` and a completion callback; newest request wins.
- `CatalogService : IHudService`: owns the `ScanCatalog`, its store and thumbnail loading.
- A **Scan** page in `SettingsPanel`: server on/off, URL, model, key (shown masked), and a **Test** button.

`Editor/`
- A build step that enables Camera Image Support, declares the camera permission and allows cleartext HTTP. `HudSceneBuilder` adds `ARRaycastManager` to the XR rig.

### Decisions made while building

- The overlay is not drawn in `Rig.CentreZone` (too small, and owned by `AlertOverlay`). `HudRig` has two flat head-locked canvases: `ToolLayer` (1200 x 800, reticle and brackets, no ray) and `ToolPanel` (360 x 360, readout and catalog, takes the ray).
- `Core/Layout/ToolPlane.cs` maps a camera-image box to the tool layer and gives the image point under the reticle, which is not the image centre.
- The seam between the mode and its parts is `Runtime/Scan/ScanSources.cs` (`ICameraFeed`, `IObjectDetector`, `ICatalogPanel`), so scene tests run the real mode with fakes.
- `Core/Scan/YoloxHead.cs` turns YOLOX output into the layout `DetectionDecoder` reads.
- A scan saved before its description arrives is updated when it does. A new scan abandons the previous request.

### Data and privacy

- Catalog (`scans/catalog.json` plus one JPEG per entry) and key (`scan-secrets.json`) are kept in the app's internal no-backup folder on the headset: other apps and a USB file browser cannot read it, and it is left out of cloud backup. In the editor they fall back to the persistent data folder.
- The key is stored with the server it was typed for and is sent only there. Changing the address means typing the key again.
- Plain HTTP is accepted only for a local IP address or `localhost`; a named server needs https. Redirects are refused and replies are capped at 256 KB.
- A private IP address is someone else's machine on another network, so the server should be switched off away from home. The app cannot tell networks apart.
- With no server set, no image leaves the headset. With one set, a crop of the scanned object goes to that server only, on each completed scan.

## Verification

- EditMode tests for every Core type above.
- Scene tests on the still photo: `scan-lock.png`, `scan-readout.png`, `catalog.png`, and a mode switch that leaves no overlay behind.
- Detector tests run on the CPU and GPU compute backends, and simulated scans of CC0 3D models write `scan-sim-<id>.png`.
- **Only a headset can show:** the permission prompt, real camera frames, detector speed and its effect on 72 Hz, bracket alignment with the real object, depth distance, and the server round trip over the LAN.

## Left to the builder

- The exact detector file and its tensor layout; input size; how many layers to run per frame.
- Layout of the readout, catalog and settings page within the comfort limits.
- Crop size and JPEG quality sent to the server and stored in the catalog.
