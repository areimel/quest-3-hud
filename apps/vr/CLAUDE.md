# CLAUDE.md

Guidance for Claude Code when working in the Unity project. This folder (`apps/vr`) is one app in a monorepo; the root `CLAUDE.md` covers the whole repo. Every path and command below is relative to `apps/vr`, and `PRD.md` and `docs/` are at the repo root.

## Overview

A Unity 6.3 LTS (6000.3.31f1) app for Meta Quest 3: a passthrough heads-up display, drawn as one curved visor, with themed productivity widgets, saved profiles, and switchable visor modes (the first is a Scan mode that identifies real objects). `PRD.md` is the source of truth for scope, design and build phases. Read it before feature work, and update it when a decision changes.

The project was generated from Unity's Mixed Reality template (OpenXR, OpenXR: Meta, XR Interaction Toolkit, AR Foundation, URP). `Assets/MRTemplateAssets`, `Assets/Samples` and `Assets/XR` are template content; the app's own code is all under `Assets/Hud`.

## Environment

- Development is on Ubuntu 24.04 with 13 GB RAM and integrated graphics, using the `unity` CLI in batch mode. The Unity editor window is not normally open.
- **Only one Unity process can use the project at a time.** Never start a test or build while another is running, and tell subagents not to launch Unity.
- Meta does not support Linux for Quest development. There is no headset preview from the editor: the loop is build, install, look in the headset.
- Claude cannot see inside the headset. End each feature with a short checklist of what the owner should see and try. `tools/test.sh PlayMode` gives pictures of the HUD without a headset.

## Commands

| Command | Purpose | Time |
| --- | --- | --- |
| `tools/test.sh` | EditMode tests for `Hud.Core`; also the quickest compile check | about 1 min |
| `tools/test.sh PlayMode` | Loads the real scene, builds every profile and theme, saves pictures to `Logs/shots/` | about 1 min |
| `tools/test.sh EditMode <filter>` | Tests whose names match the filter | |
| `tools/build.sh` | Android APK to `Builds/quest3hud.apk` (`--dev` for a development build) | about 8 min |
| `tools/headset/headset.sh <command>` | Everything over USB or Wi-Fi adb: `connect`, `deploy`, `logs`, `capture`, `cast`; `--help` lists them | |
| `tools/deploy.sh` | Installs and launches on the connected headset (shortcut for `headset.sh deploy`); `--align` also turns on the controller alignment view (development builds only) | about 10 s over Wi-Fi |
| `tools/scene.sh` | Regenerates `Assets/Scenes/Hud.unity` | |
| `tools/screenshot.sh` | Saves a headset screenshot into `Logs/`: one view as `.jpg`, or `--both-eyes` as `.png` | |
| `tools/logs.sh` | Pulls the headset's session logs into `Logs/headset/`; `--summary` also summarises the newest, `--watch` only follows logcat, `--perf` the frame rate, `--crash` and `--save` keep logcat | |
| `tools/export-detector.sh` | Re-exports the YOLO11n detector, in a Python venv outside the repo | |
| `tools/fetch-meta-controllers.sh` | Copies Meta's Touch Plus controller models into the git-ignored `Assets/ThirdParty/` (asks to accept Meta's SDK licence) | 184 MB download |

On the headset the app is called **VR HUD - dev** and is listed under Library > Unknown Sources (not with Store apps). `Editor/AppIdentity.cs` sets that name and the icon on every APK build, from `Assets/Hud/Icon/` (source: Iconify `fluent:headset-vr-24-filled`, MIT). Change them there, not in Player Settings. Keep the application id `com.areimel.quest3hud`: a new id installs a second app without the saved settings and pairings.

**Headset over Wi-Fi:** after each headset restart, plug in USB once and run `tools/headset/headset.sh connect setup`; then the cable can come out. About two minutes after the headset goes to sleep it stops answering until it is put on again. Never uninstall the app to get past a signature error: that erases its saved data. Guides: `docs/headset-wifi/`. After changing the scripts run `tools/headset/tests/run.sh` (no headset needed).

Logs go to `Logs/`. After changing UI code, run `tools/test.sh PlayMode` and look at the pictures in `Logs/shots/`. It writes `profile-<id>.png`, `visor-<id>-wide.png`, `theme-<id>.png`, `edit-mode.png`, `edit-move.png`, `alert.png`, `scan-lock.png`, `scan-readout.png`, `scan-crop.png`, `scan-sim-<id>.png`, `catalog.png`, `catalog-entry.png`, `catalog-notes.png`, `settings-scan.png`, `settings-page-<n>.png` (1 to 10), `settings-menus.png`, `radial-modes.png`, `radial-profiles.png`, `settings-logs.png`, `pair-mode.png`, `settings-pairing.png`, `resources-<skin>-<section|theme|alert>.png` (skin in lower case), `options-<section>.png`, `options-<section>-readings.png`, `phone-<widget>-<section>.png`, `phone-widgets-<theme>.png`, `heading-phone-<theme>.png`, `weather-phone.png`, `settings-phone.png`, `pair-mode-phone.png`, `pointer-hit.png`, `pointer-edge.png`, `pointer-idle.png`, `hands.png`, `controllers.png`, `controllers-align.png`, `controller-align-side.png` and `controller-align-top.png`, on a flat grey stand-in for the room.

## Architecture

```
Assets/Hud/
  Core/       Hud.Core: plain C#, no UnityEngine. Visor surface, sections, sway and follow maths, theme
              tokens, profiles and group editing, AppState, JSON stores, widget logic,
              Visor/ (mode ids and rules), Scan/ (detections, target lock, scan timing, catalog,
              server request and reply), Layout/ToolPlane (camera image to tool layer),
              Events/ (the event bus and event structs),
              Log/ (entries, ring buffer, JSON lines, retention),
              Link/ (pairing payload and proof, messages, sockets, client, revisions and sync, QR decode),
              Monitor/ (resource feed: catalog, samples, monitor, snapshot),
              Phone/ (phone readings, staleness, what to ask for, north, weather's place),
              Menus/ (stick menu settings, slots, ring maths and state)
  Runtime/    HudBootstrap -> HudApp (composition root), HudRig (section canvases), HudFollow,
              Log/ (HudLogService, FileLogSink, ConsoleLogSink, EarlyLog), HudReactions,
              WidgetHost, AlertOverlay, EditMode + SectionOverlay, SettingsPanel, HudInput,
              Ui/ (themed element factory and instrument kit), Visor/ (rails, materials, mesh subdivision,
              ray-caster, VisorEffects, VisorGlass), EntranceMotion,
              Widgets/ (one file each), Services/, Monitor/ (resource sources, Skins/),
              Phone/ (phone sources: the link, or a simulated phone),
              Modes/ (IVisorMode, VisorModeRegistry, VisorModeHost),
              Scan/ (ScanMode, overlay, readout, camera feeds, ObjectDetector, DepthLocator, ScanReporter),
              CatalogPanel, ScanSettingsPage, LogsSettingsPage, PairingSettingsPage, PhoneSettingsPage,
              Link/ (LinkService, its connection, content, pictures and Scan server, pair overlay)
              Pointer/ (HudPointers: ray style, landing dot and haptics for each interactor),
              Hands/ (HudHands: restyles the rig's hand visuals), Controllers/ (ControllerModels, ControllerVisual, ControllerGrip, ControllerAlignmentView),
              Menus/ (RadialMenus, RadialMenuView), MenusSettingsPage
  Editor/     HudSceneBuilder, BuildScript, AppIdentity, SystemKeyboardManifest, ScanBuildSettings, CleartextManifest
  Tests/      EditMode tests for Core        PlayTests/  scene smoke tests, Models/ (CC0 test models)
  Resources/hud/  themes/*.json, profiles/*.json, fonts/*.ttf, shaders/, scan/ (detector-yolo11n.onnx, detector.onnx, labels.txt)
```

- `HudBootstrap` creates `HudApp` after scene load. `HudApp.Rebuild()` destroys and recreates every widget whenever the theme, profile or layout changes, so nothing restyles in place.
- `HudRig` keeps one flat canvas per section on the visor plane, a canvas for the rails, and a flat head-locked centre layer. The shaders bend the plane. `HudFollow` moves it (Sway by default).
- A profile (format version 2) is a list of groups, each assigned to a section. `WidgetHost` places them with `SectionFlow`. All group edits go through `ProfileEditor`.
- Profiles hold arrangement only (theme, follow mode, groups, per-placement options). Notes, the timer, weather location and preferences are shared content in `AppState`. Both autosave to the headset's persistent data folder.
- `HudApp.Modes` (`VisorModeHost`) holds the one active visor mode; left Y cycles them. Edit mode and emergency alerts suspend a mode. Modes draw on two flat head-locked canvases, `Rig.ToolLayer` (reticle and brackets, no ray) and `Rig.ToolPanel` (readout and catalog, takes the ray), never in `Rig.CentreZone`, which belongs to `AlertOverlay`.
- `ScanMode` only wires its parts, which it gets from `ScanSources.Create`: a camera feed (`QuestCameraFeed` on the headset, `StillCameraFeed` scanning a photo elsewhere), `ObjectDetector` (Sentis, sliced over frames; YOLO11n by default, `DetectorModel.Shared`, with YOLOX-Tiny kept as `DetectorModel.YoloxTiny`), the catalog panel, and the describer and save hooks. Scene tests pass fakes through the same seam, or a rendered CC0 test model (`RenderedCameraFeed`, in `PlayTests/Models/`) that the real detector scans.
- `HudApp.Events` (`HudEvents`) carries app-wide announcements as typed structs. It sits next to a class's own C# events, which stay for local wiring, and does not replace them.
- `HudLogService` is the first service made and the last closed. It writes `persistentDataPath/logs/session-<time>.jsonl` on a background thread, keeps 10 sessions, mirrors entries to logcat and captures Unity's own log. Detailed entries are made only while the switch on the Logs settings page is on (on by default in development builds) and are not mirrored.
- `HudReactions` is the one place where events drive effects.
- `LinkService` (`HudApp.Link`) holds two links, `Pc` and `Phone`, each with its own pairing, and syncs content with both; the wire contract is `docs/companion/protocol.md` (the phone is section 12). It gets its files and socket from `LinkParts`, which tests fake.
- `PairMode` reads the PC's or phone's QR code. It is not in `VisorModeRegistry`: `PairingSettingsPage` and `PhoneSettingsPage` enter it, and it returns to the previous mode. The Phone settings page also holds the **Use phone location** and **Use phone north** toggles.
- `PhoneSensorService` (in `HudServices.CreateAll`) reads an `IPhoneSource` (`LinkPhoneSource` in the app, `SimulatedPhoneSource` in tests) into `PhoneMonitor`. It subscribes only to what the widgets on show want (`PhoneWants`), within the two headset-only toggles, and keeps the corrected north (`NorthCorrection`). `docs/phone-feed.md` describes the feed.
- `ResourceService` (in `HudServices.CreateAll`) reads the headset once a second through an `IResourceSource` (`QuestResourceSource` on the headset, `SimulatedResourceSource` elsewhere) into `ResourceMonitor`, which keeps the resource feed: `Latest` (typed) and `Json`. The feed stays inside the app; `docs/resource-feed.md` describes it.
- Saved scans and the server key live in the app's internal no-backup folder on the headset (`HudStorage`), never in `state.json`. The key is bound to the server it was typed for.
- `HudApp.Pointers`, `HudApp.Hands` and `HudApp.Controllers` restyle the XR rig from code: they find the rig's interactors, hand visuals and controller visuals after scene load, and `Rebuild` hands them the theme accent. The scene is not edited for them. Sizes and touch logic are in `Core/Pointer/PointerMath` and `Core/Controllers/ControllerTouchState`.
- `ControllerModels` loads Meta's Touch Plus models from `Resources/MetaTouchPlus` when `tools/fetch-meta-controllers.sh` has put them in `Assets/ThirdParty/` (git-ignored, Meta's SDK licence, see `Assets/Hud/Licenses/META-SDK-NOTICE.md`). Without them it keeps the template controller. Never commit or modify those files. The models and the stick-menu ring hang from a `ControllerGrip` (see Gotchas), because Meta's offset is measured from the grip pose, not aim. `ControllerAlignmentView` is a development-only diagnostic: see-through models, with poses logged to `controller.poses`, `aim` and `head`.
- Canvas units are millimetres at 1 m viewing distance. Sections are defined once in `Core/Layout/Sections.cs`.
- `HudApp.Menus` (`RadialMenus`) runs one thumbstick menu per controller: modes on the left, profiles on the right by default (`AppState.Menus`). The ring is a world-space canvas on the controller, built with `FlatUi`; the slots come from `MenuSlots` in `Hud.Core`, which greys a mode slot whose id is not registered. Scene tests drive it with `RadialMenus.Feed`.

## Rules

- **Build the HUD from code.** The scene holds only the XR rig. Do not add HUD objects, prefabs or serialized references to scenes. Do not hand-edit `Hud.unity`; change `HudSceneBuilder` and run `tools/scene.sh`.
- **One source of truth each.** Widgets exist in `WidgetRegistry`; services in `HudServices.CreateAll`; colours, fonts and timings come from `ThemeTokens`; elements are created through `Ui`; sections come from `SectionLayout` and the bend from `VisorSurface`. Never hard-code a colour, font, size or position in a widget.
- **A new visor mode is one file** implementing `IVisorMode`, plus one line in `VisorModeRegistry`. It must leave nothing behind on `Exit` and draw nothing while suspended. A camera-based mode gets its feed from `CameraFeeds.Create`.
- **A new widget is one file** deriving from `WidgetBase`, plus one registry line with its minimum size for each form it supports. Giving that line `options:` gives the widget an Options menu in edit mode. **A new theme is one JSON file** (numeric file-name prefix sets its order). If a change needs more than that, fix the abstraction rather than working around it.
- **A new resource skin is one file** implementing `IResourceSkin`, plus one line in `ResourceSkins` and its name in the `skin` option of `hud-contract.json`. See `docs/resource-feed.md`.
- **Widgets draw no cards or borders.** Do not call `Ui.Panel` (`WidgetHost` does). Align with `Ui.AnchorFor` / `Ui.AlignFor` and space with theme metrics. Opaque plates come only from `Ui.Dialog`.
- **Put logic in `Hud.Core`** with tests; keep widgets thin. Widgets keep no state of their own beyond element references.
- **Log through `HudLog`**, never `Debug.Log`, in `Runtime/`. An area is a short lower-case word.
- **A new event is one struct** in `Core/Events/` implementing `IHudEvent`, described only through `LogFields` (numbers, flags, ids, short names). Add any string field to the list in `EventCatalogueTests`. Never put free text, a secret, a location, note text, an address or a device name in an event: the log folder can be read over USB. For an entry wanted only in detailed logs, call `HudLog.Event(e, detailed: true)` instead of publishing.
- **Use wall-clock time** (`HudTime`) for anything time-based, so it survives pause and headset sleep.
- **Keep files under about 300-400 lines.** Extract shared code on the third real repetition, not earlier.
- **Comfort limits:** widgets stay within about +/-30 degrees horizontal and +10/-30 degrees vertical at about 1 m; text no smaller than `TextStyle.Small`; controls at least `ControlHeight`; the centre section holds no widgets; no constant blinking; effects brief and switchable off.
- **Dependencies:** do not add a package without a clear need. Never commit paid assets or secrets.
- **Originality:** themes are inspired by game HUD conventions but contain no game assets, logos or fonts. Fonts must be open-licence (licences in `Assets/Hud/Licenses`).

## The gamedev skill

`.claude/skills/gamedev` (repo root) is a third-party skill for looks, feel, sound and speed. The rules in this file win over it. Where its defaults do not fit this app:

- **Frame limit:** 72 Hz on the headset (13.9 ms), not its default of 60 fps on this PC. PC timings prove nothing about the Quest; mark speed results unverified until measured on the headset.
- **Rendering:** this app uses URP. The skill's tested Unity values are for HDRP: treat them as ideas, not start values.
- **Pictures:** use `tools/test.sh PlayMode` and `tools/screenshot.sh`. Do not copy its `FixedShots.cs` into `Assets/`; it takes over the main camera, which the headset controls.
- **Sound:** it bans generated sounds, but the alert beep in `AlertOverlay` is generated in code. Leave it unless the owner asks.
- **Scripts:** ask the owner before running its `fetch_refs.py`, or its `sound_check.py` on downloaded files. They handle untrusted web content without enough checks (addresses, text written to `SOURCES.md`, audio formats passed to `ffmpeg`).
- For URP setup steps, prefer the Unity skills (`light-scene`, `urp-postprocessing`) when they are installed.

## Gotchas

- C# 9 only: no file-scoped namespaces, raw string literals or global usings.
- `XRSimulationPreferences` and `XRSimulationRuntimeSettings` under `Assets/XR` are generated by Unity and git-ignored. Each build moves them to `Assets/XR/Temp` and back; `tools/build.sh` clears that folder when an interrupted build has left it behind.
- `HudApp.Rebuild()` calls `StopAllCoroutines()` on the app. Do not run long-lived coroutines on `HudApp` from a service; use request callbacks (see `WeatherService`).
- `HudApp.FlatUi` and `HudApp.Ui` are replaced on every rebuild. Never cache them across rebuilds.
- Inside a widget, `Ui` is the instance property, so static helpers need an alias: `using HudUi = Hud.Ui;` then `HudUi.Layout(...)`.
- Effects (glow, emission, scanlines, grain, fringe, pulse) live in `Resources/hud/shaders/HudVisorFx.cginc` and are driven only by shader globals that `VisorEffects.Apply` sets from `EffectDials.Resolve(theme, state)` in `HudApp.Rebuild`. Add no post-processing and no new shader keywords (`GLOW_ON` and `HUD_FX_FRINGE` already double the variants). Text materials and line sprites read `VisorEffects.Current` when they are made, so the dials must be applied before the `Ui` is built.
- `VisorEffects.Tick` takes seconds since launch, not epoch seconds (a float cannot step those smoothly). `VisorEffects.Kicked` is a static event: unsubscribe.
- `VisorGlass` (tint, vignette, rim, smudge, motes) is plain meshes under the rig's head-locked centre, not a canvas, so no ray can hit it. Its ring shape is shared with `MoteField.RingPoint`.
- Sliders (`HudSlider`) commit on release, because committing rebuilds the panel under the ray.
- Entrances are ticked by `WidgetHost.Frame` through `EntranceMotion`; anything that animates on entry implements `IRevealable` and rests at 1.
- The bend exists twice: `VisorSurface.Bend` (C#) and `Resources/hud/shaders/HudVisor.cginc` (HLSL). Change them together.
- The forked shaders live in `Resources` so builds include them, and their TMP outline and underlay keywords are `multi_compile` (materials are made at runtime).
- A label placed with a hand-set size must set `overflowMode` to `Overflow`, or the kit's ellipsis can hide it entirely in fonts with tall lines.
- The centre layer (`Rig.CentreZone`) is unbent and head-locked: build it with `HudApp.FlatUi`, not `Ui`, or the ray misses.
- Rect masks are untested on the visor shaders (they clip in flat canvas space) and nothing uses one. Check in a picture before relying on one.
- A mode's `Redraw` runs after every rebuild: fetch `HudApp.FlatUi` there and never keep it.
- The camera opens and closes only by restarting passthrough (toggling `ARCameraManager` with `ARCameraFeature.cameraImageSupportEnabled` changed while it is off). `QuestCameraFeed` clears that flag before scene load so the camera stays shut outside Scan mode.
- The detector and the feed share two alternating frame textures: the feed fetches a new frame only when the detector is idle, so the frame behind the latest result stays valid for cropping. Do not fetch frames on a timer.
- Preprocessing and head decode come from `DetectorModel`: YOLO11n takes RGB 0..1 and gives 1x84x3549, channels first; YOLOX-Tiny takes BGR 0..255 and needs `YoloxHead.Expand`. `ObjectDetector` letterboxes both at the top-left with grey 114. `DetectorBudget.Shared` is the per-frame work limit.
- Scene tests run on Vulkan (`tools/test.sh` passes `-force-vulkan`): GPU compute on this PC's OpenGL gives wrong YOLO11n output, and the GPU compute runs are skipped on OpenGL.
- `HudEvents` is for the main thread only; `HudLog` may be called from any thread.
- The Logs settings page keeps its filter while the app lives, so a scene test resets it.
- Development builds bind left X to step the detector's work limit (in Scan mode) and right B to write a log mark.
- Plain HTTP is accepted only for local IP addresses (`LocalNetwork.IsLocalHost`); names need https. Never log the server key, a picture or a request body.
- Scene tests that enter Scan through the registry run the real detector on the CPU; tests of the mode itself pass fakes with `new ScanMode(_ => sources)`. The registry path uses the default backend, which is CPU in the editor.
- The headset reads detector output with `ReadbackAndCloneAsync()`. Do not go back to `ReadbackRequest()` with `DownloadToArray()`: `com.unity.ai.inference` 2.6.1 recycles GPU buffers on the GPU compute backend (on this PC too), so that read-back can be longer than the output tensor (519,168 values instead of 301,665) and stops the detector.
- A failed detector pass is dropped and the next frame is tried. Only after 3 failures in a row does the wearer see "The object detector stopped." The count lives in `Hud.Core` (`Core/Scan/RetryBudget.cs`).
- `ObjectDetector` takes an optional compute backend. `ScanPipelineTests` and `ScanSimulatedTests` run on both the CPU and the GPU compute backend; the GPU runs are skipped on OpenGL or when the PC has no compute shader support. The headset uses GPU compute, so a detector change must pass the GPU runs.
- Codex one-shot reviews cannot read the repo from inside Claude Code's sandbox: pass the files on stdin.
- `LinkSocket` has no send or idle timeouts of its own: `LinkClient` and `LinkSync` time every step. If `ClientWebSocket` fails on the device, `LinkTransports.Create(false)` is the plain TCP fallback.
- A change applied from the PC must not create a new revision, or it echoes back.
- `sync.json` is saved only after the content it describes is on disk; otherwise a crash lets old content overwrite the PC's.
- Never log or show a pairing secret, code, key, proof, nonce, QR text, header or body.
- Never log a location, or a phone message body. The phone's place lives in `PhonePlace` and never enters `State.Weather`, which is saved and synced.
- A test that connects a simulated phone must switch `UsePhoneLocation` off or call `WeatherService.UseRequests`, or a real weather request is made.
- XRI draws its ray in a before-render callback that never runs without a headset display. A scene test that wants the ray in a picture calls the line's `UpdateLineVisual` itself (see `PointerTests.Shot`). The landing dot must read the interactor's own end point and is never smoothed on its own.
- XRI's hand affordance receivers overwrite the hand material's edge and finger colours through property blocks; `HudHands` recolours their themes instead of fighting them.
- One MonoBehaviour per file, named after its class; widgets and services are plain classes.
- `Hud.Core` types are created by Newtonsoft JSON through reflection; `Assets/Hud/link.xml` keeps them from being stripped. Persisted types need public get/set properties and a parameterless constructor.
- Shipped JSON lives in `Resources`, not `StreamingAssets`, because `StreamingAssets` cannot be read with `System.IO` on Android.
- Unity re-serialises template `.meta` and material files on import; that noise is expected.
- The scene builder removes the template rig's `Locomotion` and `Teleport Interactor` objects and clears the stick actions on each `ControllerInputActionManager`: the sticks belong to the menus, and the template's teleport mode hides the pointer. Run `tools/scene.sh` after changing that list.
- Anything attached to a controller's body goes under a `ControllerGrip`, never directly under the controller object, which is at the aim pose.

## Git

- Stage files by name. Never commit `Library/`, `Temp/`, `Logs/`, `Builds/` or `*.apk`.
- Commit a `.meta` file together with the asset it belongs to. New files get their `.meta` the next time Unity runs.
