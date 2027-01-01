# Quest 3 HUD

A video-game-style heads-up display for the real world. A Unity app for Meta Quest 3 that draws a curved visor over passthrough, with productivity widgets around the edges of your view, switchable themes and saved profiles.

> **Status: not yet tested on a headset.** The visor, six widgets, three themes, three profiles and edit mode are implemented and pass automated tests. A fresh APK build and on-headset testing are next. See [PRD.md](PRD.md) for the full plan.

```
  ╭────────────────╴  ╶────────────────╴  ╶────────────────╮
  │ 15:22                W · NW · N                18°C   │
  │ TO-DO                                                 │
  │ ☐ print case         (centre kept clear)              │
  │ 82%                       04:32                       │
  ╰────────────────╴  ╶────────────────╴  ╶────────────────╯
```

## What it is for

For developers, techies and DIY makers who want glanceable information while their hands and eyes are on real work: at a workbench, at a desk, or moving around the house.

## In the first release (v0.1.0)

- **Widgets:** clock, timers (countdown, stopwatch, Pomodoro), headset battery and session time, notes and checklists, weather, heading strip.
- **Visor:** one curved surface with thin rails, no cards, and a clear centre for emergency alerts.
- **Themes:** Aegis (calm teal), Neon Fault (violet street hacker), Phosphor (green terminal).
- **Profiles:** Workbench, Desk and Roam, each with its own layout, theme and follow behaviour. Widgets sit in groups that you move between sections. Changes save automatically.
- **Follow modes:** sway (locked to your head with a little play, default), lazy follow, locked, or pinned in the room.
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
| Left menu button | Edit mode: add, move, join, split, reorder and remove groups; settings panel |
| Left thumbstick click | Next profile |
| Right thumbstick click | Recentre the HUD in front of you |

The menu button and right thumbstick click also acknowledge an alert.

## Building

You need Unity 6000.3.31f1 with Android Build Support, the [Unity CLI](https://unity.com) (`unity` on your PATH), `adb`, and a Quest 3 or 3S in developer mode. Development so far is on Ubuntu 24.04.

```bash
cd apps/vr
tools/test.sh             # logic tests
tools/test.sh PlayMode    # scene tests; saves pictures to Logs/shots/
tools/build.sh            # builds Builds/quest3hud.apk (about 8 minutes)
tools/deploy.sh           # installs and launches on the connected headset (USB or Wi-Fi)
```

After one USB setup you can install, read logs, take screenshots and cast over Wi-Fi: see [docs/headset-wifi](docs/headset-wifi/README.md).

The app is built from Unity's Mixed Reality project template. Folders `Assets/MRTemplateAssets`, `Assets/Samples` and `Assets/XR` are Unity template content under Unity's own licence terms; the app's code is in `apps/vr/Assets/Hud`.

## PC companion

A Linux desktop app (`apps/desktop`) that pairs with the headset over your local network. Use it to edit profiles, notes, to-dos, the timer and preferences, browse saved scans and chat with an assistant. Built for Ubuntu 24.04 x64.

**Install** from the `.deb`, which also adds the `hud` command:

```bash
pnpm install && pnpm dist     # writes apps/desktop/release/
sudo apt install ./apps/desktop/release/quest3-hud-companion_0.1.0_amd64.deb
```

The AppImage is the desktop app only, with no `hud` command. It needs `libfuse2t64` on Ubuntu 24.04.

**First pairing.** Put the headset and the PC on the same network. In the app, open Headset and choose Pair headset. On the headset, open the settings panel in edit mode, choose Pair with PC and look at the QR code. If the camera cannot read it, type the address and code shown under it.

**Command line.** `hud` uses the running app, or starts a background service when the app is closed.

```bash
hud ops                        # every operation
hud notes lists
hud notes add-line --list-id to-do --text "Order filament"
hud pair                       # pair from the terminal
hud service status
hud service stop               # a background service only; quit the app to stop its own
```

**MCP.** To give an MCP client the same operations as tools:

```json
{ "mcpServers": { "quest3hud": { "command": "/usr/bin/hud", "args": ["mcp"] } } }
```

**Data** lives in `$XDG_DATA_HOME/quest3hud` (normally `~/.local/share/quest3hud`), and stays there when the package is removed. Set `HUD_HOME=<dir>` to keep the database and socket somewhere else.

**Demo without a headset:**

```bash
export HUD_HOME=/tmp/hud-demo   # leaves your real data alone
hud dev fake-headset            # pairs, syncs and makes small edits; Ctrl-C stops it
hud service stop
```

From a checkout, use `packages/cli/bin/hud` in place of `hud`.

## Android companion

A phone app (`apps/android`, Android 10 or newer) that pairs with the headset over your local network, beside the PC companion or without it. It lends the headset the phone's location, compass, steps, battery and signal, and edits the active profile, preferences, notes, the timer and the weather place. The phone's hotspot also gives the headset mobile data. **Nothing has run on a phone or a headset yet.**

```bash
cd apps/android && ./gradlew assembleDebug
adb install -r app/build/outputs/apk/debug/app-debug.apk
```

Build notes, the first-run checklist and known limits are in [apps/android/README.md](apps/android/README.md).

## Licence

[MIT](LICENSE) for the code in `apps/vr/Assets/Hud`, `apps/vr/tools`, `apps/desktop`, `apps/android` and `packages`. Themes are original designs inspired by game HUD conventions and include no assets from any game. Fonts are from Google Fonts under the SIL Open Font License. The YOLO11n detector model in `apps/vr/Assets/Hud/Resources/hud/scan/` is Ultralytics' and is under AGPL-3.0, not MIT; see `apps/vr/Assets/Hud/Licenses/AGPL-3.0-ultralytics-yolo11n.md`.
