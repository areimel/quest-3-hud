# Quest 3 HUD

A video-game-style heads-up display for the real world. A Unity app for Meta Quest 3 that pins productivity widgets around the edges of your view over passthrough, with switchable themes and saved profiles.

> **Status: first build, not yet tested on a headset.** The six widgets, three themes, three profiles and edit mode are implemented and pass automated tests, and the APK builds. On-headset testing and polish are next. See [PRD.md](PRD.md) for the full plan.

```
 ┌ 12:47 Tue ──────────────── ◄ N ─ NE ─ E ► ─────────── 18°C ☁ ┐
 │ TODO                                                         │
 │ ☑ flash fw                                                   │
 │ ☐ print case             (centre kept clear)                 │
 │                                                              │
 └ NOTES ────────────── ⏱ 04:32 solder cure ──────────── 🔋 82% ┘
```

## What it is for

For developers, techies and DIY makers who want glanceable information while their hands and eyes are on real work: at a workbench, at a desk, or moving around the house.

## In the first release (v0.1.0)

- **Widgets:** clock, timers (countdown, stopwatch, Pomodoro), headset battery and session time, notes and checklists, weather, heading strip.
- **Themes:** Aegis (calm cyan visor), Neon Fault (red and cyan glitch), Phosphor (green terminal).
- **Profiles:** Workbench, Desk and Roam, each with its own layout, theme and follow behaviour. Edit them and save your own.
- **Follow modes:** lazy follow (default), locked to your head, or pinned in the room.
- **Controls:** Quest controllers. Hand tracking comes later.

Limit to know about: Quest does not let apps draw over other apps, so the HUD is visible only while this app is open.

## Built with

- Unity 6.3 LTS, Universal Render Pipeline
- Unity Mixed Reality template: OpenXR, XR Interaction Toolkit, AR Foundation
- uGUI and TextMeshPro, Newtonsoft JSON
- [Open-Meteo](https://open-meteo.com/) for weather

## Controls

| Control | Action |
| --- | --- |
| Trigger on a widget button | Press it |
| Left menu button | Edit mode: move, add and remove widgets; settings panel |
| Left thumbstick click | Next profile |
| Right thumbstick click | Recentre the HUD in front of you |

## Building

You need Unity 6000.3.31f1 with Android Build Support, the [Unity CLI](https://unity.com) (`unity` on your PATH), `adb`, and a Quest 3 or 3S in developer mode. Development so far is on Ubuntu 24.04.

```bash
tools/test.sh             # logic tests
tools/test.sh PlayMode    # scene tests; saves pictures of each profile to Logs/shots/
tools/build.sh            # builds Builds/quest3hud.apk (about 8 minutes)
tools/deploy.sh           # installs and launches on the connected headset
```

The app is built from Unity's Mixed Reality project template. Folders `Assets/MRTemplateAssets`, `Assets/Samples` and `Assets/XR` are Unity template content under Unity's own licence terms; the app's code is in `Assets/Hud`.

## Licence

[MIT](LICENSE) for the code in `Assets/Hud` and `tools`. Themes are original designs inspired by game HUD conventions and include no assets from any game. Fonts are from Google Fonts under the SIL Open Font License.
