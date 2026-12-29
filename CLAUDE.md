# CLAUDE.md

Guidance for Claude Code when working in this repository.

## Overview

A Unity 6.3 LTS app for Meta Quest 3: a passthrough heads-up display with themed productivity widgets and saved profiles. `PRD.md` is the source of truth for scope, design and build phases. Read it before starting feature work, and update it when a decision changes.

**Current state:** Phase 0 (docs). The Unity project does not exist yet; commands and paths below describe the intended layout and are confirmed in Phase 1. Update this file as they become real.

## Environment

- Development is on Ubuntu 24.04 with 13 GB RAM and integrated graphics. Prefer batch-mode Unity commands over opening the editor, and do not run two Unity processes at once.
- Meta does not support Linux for Quest development. There is no headset preview from the editor: the loop is build, `adb install`, look in the headset.
- Claude cannot see inside the headset. End each feature with a short checklist of what the owner should see and try.

## Commands (planned)

| Command | Purpose |
| --- | --- |
| `tools/test.sh` | EditMode tests for `Hud.Core` in batch mode |
| `tools/build.sh` | Batch-mode Android build to `Builds/` |
| `tools/deploy.sh` | `adb install -r` and launch on the connected headset |
| `tools/screenshot.sh` | Pull a headset screenshot over adb |

## Architecture

```
Assets/Hud/
  Core/      plain C#, no scene access: models, JSON schemas, layout maths, timer logic, parsing, stores
  Runtime/   HudBootstrap, HudRig, SlotLayout, UiKit, ThemeApplier, Widgets/, EditMode, SettingsPanel
  Editor/    BuildScript and setup checks
  Tests/     EditMode tests for Core
Assets/StreamingAssets/hud/   themes/*.json, profiles/*.json
```

## Rules

- **Build the HUD from code.** The scene holds only the XR rig and a bootstrap object. Do not add HUD objects, prefabs or serialized references to scenes.
- **One source of truth each.** Widgets exist in `WidgetRegistry`; colours, fonts and timings come from `ThemeTokens`; UI elements are created through `UiKit`; slot positions come from `SlotLayout`. Never hard-code a colour, font or position in a widget.
- **A new widget is one file** deriving from `WidgetBase`, plus one registry line. **A new theme is one JSON file.** If a change needs more than that, the abstraction is wrong; fix it rather than working around it.
- **Put logic in `Hud.Core`** and test it there. `Hud.Runtime` should be thin.
- **Use wall-clock time** for anything time-based, so it survives pause and headset sleep.
- **Keep files under about 300–400 lines.** Extract shared code on the third real repetition, not earlier; leave look-alike code separate when it represents different rules.
- **Comfort limits:** widgets stay within about ±30° horizontal and +10°/−30° vertical at about 1 m; text at least about 0.6° tall; no constant blinking; effects are brief and can be turned off.
- **Dependencies:** do not add a package without a clear need. Never commit Unity or Meta package sources, paid assets, or secrets. Packages are referenced in `Packages/manifest.json`.
- **Originality:** themes are inspired by game HUD conventions but contain no game assets, logos or fonts. Fonts must be open-licence.

## Git

- Stage files by name. Never commit `Library/`, `Temp/`, `Builds/` or `*.apk`.
- Unity `.meta` files are committed together with the asset they belong to.
