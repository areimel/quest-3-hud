# CLAUDE.md

Guidance for Claude Code when working in this repository.

## Overview

A Unity 6.3 LTS (6000.3.31f1) app for Meta Quest 3: a passthrough heads-up display, drawn as one curved visor, with themed productivity widgets and saved profiles. `PRD.md` is the source of truth for scope, design and build phases. Read it before feature work, and update it when a decision changes.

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
| `tools/deploy.sh` | `adb install -r` and launch on the connected headset | |
| `tools/scene.sh` | Regenerates `Assets/Scenes/Hud.unity` | |
| `tools/screenshot.sh` | Pulls a headset screenshot over adb into `Logs/` | |

Logs go to `Logs/`. After changing UI code, run `tools/test.sh PlayMode` and look at the pictures in `Logs/shots/`. It writes `profile-<id>.png`, `visor-<id>-wide.png`, `theme-<id>.png`, `edit-mode.png`, `edit-move.png` and `alert.png`, on a flat grey stand-in for the room.

## Architecture

```
Assets/Hud/
  Core/       Hud.Core: plain C#, no UnityEngine. Visor surface, sections, sway and follow maths, theme
              tokens, profiles and group editing, AppState, JSON stores, widget logic
  Runtime/    HudBootstrap -> HudApp (composition root), HudRig (section canvases), HudFollow,
              WidgetHost, AlertOverlay, EditMode + SectionOverlay, SettingsPanel, HudInput,
              Ui/ (themed element factory), Visor/ (rails, materials, mesh subdivision, ray-caster),
              Widgets/ (one file each), Services/
  Editor/     HudSceneBuilder, BuildScript, SystemKeyboardManifest
  Tests/      EditMode tests for Core        PlayTests/  scene smoke tests
  Resources/hud/  themes/*.json, profiles/*.json, fonts/*.ttf, shaders/
```

- `HudBootstrap` creates `HudApp` after scene load. `HudApp.Rebuild()` destroys and recreates every widget whenever the theme, profile or layout changes, so nothing restyles in place.
- `HudRig` keeps one flat canvas per section on the visor plane, a canvas for the rails, and a flat head-locked centre layer. The shaders bend the plane. `HudFollow` moves it (Sway by default).
- A profile (format version 2) is a list of groups, each assigned to a section. `WidgetHost` places them with `SectionFlow`. All group edits go through `ProfileEditor`.
- Profiles hold arrangement only (theme, follow mode, groups, per-placement options). Notes, the timer, weather location and preferences are shared content in `AppState`. Both autosave to the headset's persistent data folder.
- Canvas units are millimetres at 1 m viewing distance. Sections are defined once in `Core/Layout/Sections.cs`.

## Rules

- **Build the HUD from code.** The scene holds only the XR rig. Do not add HUD objects, prefabs or serialized references to scenes. Do not hand-edit `Hud.unity`; change `HudSceneBuilder` and run `tools/scene.sh`.
- **One source of truth each.** Widgets exist in `WidgetRegistry`; services in `HudServices.CreateAll`; colours, fonts and timings come from `ThemeTokens`; elements are created through `Ui`; sections come from `SectionLayout` and the bend from `VisorSurface`. Never hard-code a colour, font, size or position in a widget.
- **A new widget is one file** deriving from `WidgetBase`, plus one registry line with its minimum size for each form it supports. **A new theme is one JSON file** (numeric file-name prefix sets its order). If a change needs more than that, fix the abstraction rather than working around it.
- **Widgets draw no cards or borders.** Do not call `Ui.Panel` (`WidgetHost` does). Align with `Ui.AnchorFor` / `Ui.AlignFor` and space with theme metrics. Opaque plates come only from `Ui.Dialog`.
- **Put logic in `Hud.Core`** with tests; keep widgets thin. Widgets keep no state of their own beyond element references.
- **Use wall-clock time** (`HudTime`) for anything time-based, so it survives pause and headset sleep.
- **Keep files under about 300-400 lines.** Extract shared code on the third real repetition, not earlier.
- **Comfort limits:** widgets stay within about +/-30 degrees horizontal and +10/-30 degrees vertical at about 1 m; text no smaller than `TextStyle.Small`; controls at least `ControlHeight`; the centre section holds no widgets; no constant blinking; effects brief and switchable off.
- **Dependencies:** do not add a package without a clear need. Never commit paid assets or secrets.
- **Originality:** themes are inspired by game HUD conventions but contain no game assets, logos or fonts. Fonts must be open-licence (licences in `Assets/Hud/Licenses`).

## Gotchas

- C# 9 only: no file-scoped namespaces, raw string literals or global usings.
- `HudApp.Rebuild()` calls `StopAllCoroutines()` on the app. Do not run long-lived coroutines on `HudApp` from a service; use request callbacks (see `WeatherService`).
- `HudApp.FlatUi` and `HudApp.Ui` are replaced on every rebuild. Never cache them across rebuilds.
- Inside a widget, `Ui` is the instance property, so static helpers need an alias: `using HudUi = Hud.Ui;` then `HudUi.Layout(...)`.
- The bend exists twice: `VisorSurface.Bend` (C#) and `Resources/hud/shaders/HudVisor.cginc` (HLSL). Change them together.
- The forked shaders live in `Resources` so builds include them, and their TMP outline and underlay keywords are `multi_compile` (materials are made at runtime).
- A label placed with a hand-set size must set `overflowMode` to `Overflow`, or the kit's ellipsis can hide it entirely in fonts with tall lines.
- The centre layer (`Rig.CentreZone`) is unbent and head-locked: build it with `HudApp.FlatUi`, not `Ui`, or the ray misses.
- Rect masks are untested on the visor shaders (they clip in flat canvas space) and nothing uses one. Check in a picture before relying on one.
- Codex one-shot reviews cannot read the repo from inside Claude Code's sandbox: pass the files on stdin.
- One MonoBehaviour per file, named after its class; widgets and services are plain classes.
- `Hud.Core` types are created by Newtonsoft JSON through reflection; `Assets/Hud/link.xml` keeps them from being stripped. Persisted types need public get/set properties and a parameterless constructor.
- Shipped JSON lives in `Resources`, not `StreamingAssets`, because `StreamingAssets` cannot be read with `System.IO` on Android.
- Unity re-serialises template `.meta` and material files on import; that noise is expected.

## Git

- Stage files by name. Never commit `Library/`, `Temp/`, `Logs/`, `Builds/` or `*.apk`.
- Commit a `.meta` file together with the asset it belongs to. New files get their `.meta` the next time Unity runs.
