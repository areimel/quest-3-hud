# Quest 3 HUD

A video-game-style heads-up display for the real world. A Unity app for Meta Quest 3 that pins productivity widgets around the edges of your view over passthrough, with switchable themes and saved profiles.

> **Status: early development.** The design is written; the app is not built yet. See [PRD.md](PRD.md) for the full plan and build phases.

```
 ┌ 12:47 Tue ── 82% ───────── ◄ N ─ NE ─ E ► ─────────── 18°C ☁ ┐
 │ TODO                                                         │
 │ ☑ flash fw                                                   │
 │ ☐ print case             (centre kept clear)                 │
 │                                                              │
 └ NOTES ────────────── ⏱ 04:32 solder cure ─────────── PROFILE ┘
```

## What it is for

For developers, techies and DIY makers who want glanceable information while their hands and eyes are on real work: at a workbench, at a desk, or moving around the house.

## Planned for the first release (v0.1.0)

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

## Building

Build instructions will be added once the toolchain is proven (Phase 1 in the PRD). The intended flow is:

```bash
tools/test.sh      # run unit tests
tools/build.sh     # build the APK
tools/deploy.sh    # install and launch on a connected headset
```

You will need Unity 6.3 LTS with Android Build Support, a Quest 3 or 3S in developer mode, and `adb`.

## Licence

[MIT](LICENSE). Themes are original designs inspired by game HUD conventions and include no assets from any game. Fonts are from Google Fonts under the SIL Open Font License.
