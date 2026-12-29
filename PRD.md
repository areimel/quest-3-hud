# Quest 3 HUD: Product Requirements Document

Status: MVP built, awaiting first on-headset test · Last updated: 2026-12-29

## 1. Summary

A Unity app for Meta Quest 3 that shows a video-game-style heads-up display over passthrough. Informational widgets sit around the edges of the wearer's view while they see and work in the real world. It is a productivity tool for developers, techies and DIY makers. The HUD is customisable: switchable visual themes, and saved profiles that change which widgets appear and where.

## 2. Why

Game HUDs (Halo, Metroid Prime, Cyberpunk 2077) are a well-developed design language for showing glanceable information without blocking the view. Quest 3's colour passthrough makes that usable in real life, yet existing Quest widget apps (Horizon Dock, Widgets) offer floating panels placed in the room, not a HUD that follows the wearer, and none found offer themes, profiles or developer-oriented data.

### Who it is for and when

| Situation | What the wearer needs |
|---|---|
| **Workbench / DIY**: soldering, 3D printing, repairs | Timers, checklists and notes in view while hands are busy |
| **Coding at a desk**: real monitor and keyboard seen through passthrough | Time, focus timers, notes; later build and PR status |
| **Moving around the home** | Clock, weather, to-do list always in view |

## 3. Goals, non-goals, anti-goals

**Goals (MVP, v0.1.0)**
- A passthrough app that runs on Quest 3 with a HUD of six widgets.
- Three themes and three profiles, switchable while wearing the headset, without restart.
- The wearer can rearrange widgets with controllers; changes persist.
- Comfortable for sessions of 30 minutes or more: readable text, no nausea-inducing motion, 72 Hz.
- A codebase where adding a widget or a theme is a small, isolated change.

**Non-goals (MVP)**
- Showing the HUD over other VR apps or games (the platform does not allow it; see §4).
- PC companion service, phone notifications, calendar, smart-home data.
- Hand tracking, voice control.
- Camera-based tools (QR, OCR, measuring).
- Store publication. The MVP is sideloaded.
- Support for headsets other than Quest 3 / 3S.

**Anti-goals (would make it a failure even if it works)**
- A HUD that is uncomfortable or distracting enough that the wearer takes the headset off.
- Decoration that is hard to tell apart from information.
- Copying trademarked game assets, logos or fonts. Themes are original and only inspired by genre looks.
- A widget or theme system so abstract that simple additions need changes in many files.

## 4. Platform constraints (researched December 2026)

Items marked *unverified* come from documentation or reports and are not yet tested on a headset.

- **No overlay over other apps.** Horizon OS offers no third-party overlay API; the Android overlay and app-widget permissions are prohibited for Store apps. The HUD exists only while this app is the foreground immersive app.
- **System 2D windows** (browser, remote desktop) can reportedly stay open over an immersive app. *Unverified* over a passthrough app; tested in Phase 1 because the desk use case benefits.
- **Head-locked content.** Meta advises against rigidly head-locked HUDs and against text at the periphery, and recommends content that "loosely follows the user using smoothing animation". This is guidance, not a Store rule.
- **Readable zone.** Widgets are placed within about ±30° horizontal and +10° to −30° vertical of the view centre, at about 1 m. Text is at least about 0.6° tall (roughly 11 mm at 1 m). Thin font weights are avoided.
- **Passthrough is video**, so dark, mostly opaque backplates work. Passthrough costs about 17% GPU and 14% CPU headroom.
- **Device data available:** time, headset battery, head pose. **Not available or not reliable:** true compass heading, GPS location, step data, other apps' notifications or media, calendar. Controller battery is unreliable.
- **Lifecycle.** The app keeps running under the system menu but loses input focus; it pauses when the headset sleeps. Timers must be computed from wall-clock time.
- **Text input.** The system keyboard overlay (with dictation) is available to immersive apps.
- **Network.** Normal internet permission covers internet and LAN. Cleartext HTTP needs an explicit manifest setting.
- **Development on Linux.** Unity supports Ubuntu 24.04 and Android builds. Meta lists only Windows and macOS for Quest development; APK builds over adb are reported to work on Linux, but headset preview from the editor does not. This is the project's largest risk (§12).

## 5. Approaches considered

| | A. Unity template, code-built HUD (chosen) | B. Meta XR SDK stack | C. WebXR |
|---|---|---|---|
| Base | Unity Mixed Reality template: OpenXR, XR Interaction Toolkit, AR Foundation, URP | Empty project + Meta XR Core and Interaction SDK | Web app in the Quest browser |
| For | Least dependent on Meta's editor tooling, so safest on Linux; open packages suit a public repo | Sharper compositor text layers, passthrough colour styling, Meta's themed UI kit | No Unity install; fastest iteration |
| Against | Fewer Meta-only extras | Proprietary licence; Linux editor support unverified; heavier | Not Unity; weaker device access; not a Store app |

**Chosen: A**, by the project owner. Forking a Meta sample repo was also rejected: the current ones are 50–650 MB feature showcases whose content would mostly be deleted, and no popular, current, lightweight community starter was found.

## 6. Product design

### 6.1 The HUD

```
 ┌ 12:47 Tue ──────────────── ◄ N ─ NE ─ E ► ─────────── 18°C ☁ ┐
 │ TODO                                                         │
 │ ☑ flash fw                                                   │
 │ ☐ print case             (centre kept clear)                 │
 │                                                              │
 └ NOTES ────────────── ⏱ 04:32 solder cure ──────────── 🔋 82% ┘
```

- Widgets live in **eight slots** on a curved surface about 1 m from the wearer: top-left, top-centre, top-right, left, right, bottom-left, bottom-centre, bottom-right. The centre is kept clear and is used only for brief critical alerts (for example a timer finishing).
- A slot holds one widget. A profile may leave slots empty.
- Slots come in three sizes: **corner** (four), **edge** (left, right) and **strip** (top-centre, bottom-centre). Each widget declares which sizes it supports; edit mode refuses a drop into an unsupported slot. Supported sizes: clock, battery, weather: corner and strip · timers: all three · notes/checklist: corner and edge · heading strip: strip only.

### 6.2 Follow modes

| Mode | Behaviour | Default for |
|---|---|---|
| **Lazy follow** | HUD stays put until the head turns past a dead zone (about 15–20° yaw), then eases to re-centre over about 0.3–0.5 s. Height and pitch follow gently. | Roam, Workbench |
| **Locked** | HUD is fixed to the head, like a game HUD. | none (opt-in) |
| **Room-pinned** | HUD stays where it was placed in the room; a button recentres it. | Desk |

The follow mode is stored per profile. Dead zone, easing time and distance are adjustable in settings.

Room-pinned placement lasts for the session only. On app start, or when the right thumbstick is clicked, the HUD is placed in front of the wearer. Remembering a physical spot across restarts (spatial anchors) is not in the MVP.

### 6.3 Widgets (MVP)

Every widget shows a compact glanceable state. Sizes are fixed per slot type (corner, edge, centre strip).

| Widget | Shows | Interaction | Data |
|---|---|---|---|
| **Clock** | Time, weekday, date; 12/24 h | none | Device clock |
| **Timers** | One active timer: countdown, stopwatch or Pomodoro (25/5 by default), with optional label and progress bar. Alert in the centre zone plus sound and controller haptic when it ends. | Start, pause, reset, pick preset (1, 5, 10, 25 min), switch mode | Wall-clock time; runs as an app-level service (see below) |
| **Battery + session** | Headset battery percentage and bar, charging state, time since app start. Bar changes to the alert colour under 20%. | none | Device |
| **Notes / checklist** | Up to about 6 visible lines; each line is a plain note or a tick-box item. | Tick/untick with the ray; add or edit a line with the system keyboard; delete a line | Named lists stored on the headset, shared by all profiles (see §6.5) |
| **Weather** | Current temperature, condition, today's high/low, next few hours. Shows "offline" state with last update time. | Refresh; set location (name search) and units in settings | Open-Meteo (no API key); refreshed every 15 min |
| **Heading strip** | Game-style compass bar with tick marks and cardinal letters, scrolling as the head turns. | "Set north" to the current facing direction | Head yaw relative to a wearer-set north (the headset has no reliable compass) |

**Timers run at app level, not inside the widget.** A running timer keeps going and still alerts when the wearer switches to a profile without a timers widget, and its state survives pause, sleep and app restart. In the MVP, a timer that ends while the headset is asleep or another app is in front alerts as soon as this app is visible again, marked as overdue. Sounding an alarm at the exact moment while the app is not running (Android alarm or notification) is a later item.

### 6.4 Themes

A theme is a JSON file of design tokens: colours, font, stroke width, corner style, backplate opacity, and motion timings. Widgets read tokens only. Themes are original designs.

| Theme (MVP) | Mood | Primary / accent / backplate / alert | Font (Google Fonts, OFL) | Shape | Signature motion |
|---|---|---|---|---|---|
| **Aegis** | Calm tactical visor | `#63D8FF` / `#EAF8FF` / `#0B1C2C` / `#FF5448` | Chakra Petch | Curved arcs, rounded bars | Bar segments refill in sequence |
| **Neon Fault** | Street hacker | `#FF3D6E` / `#35F0E0` / `#12090F` / `#FCEE0A` | Rajdhani | Notched corners | Brief (150 ms) slice glitch on alerts only |
| **Phosphor** | Retro terminal | `#66FF99` / `#FFC04D` / `#06130A` / `#FF6B4A` | IBM Plex Mono | Boxed grid | Type-on with cursor |

Later themes: **Brass Survey** (amber explorer visor, rings and ticks), **Blueprint** (white-on-blue maker drawings, self-drawing strokes), **Quiet Glass** (high-legibility, soft pills, Atkinson Hyperlegible).

Rules for all themes: backplates 70–85% opaque with a thin outline; no constant blinking; glitch or flash effects are brief, event-driven and can be turned off; a global brightness control scales all themes.

### 6.5 Profiles

A profile is a JSON file holding **arrangement only**: name, theme id, follow mode and its settings, slot-to-widget assignments, and per-widget view options (for example which notes list a notes widget shows, or the default timer mode).

**Content and preferences are shared across profiles** and stored separately: notes lists, the running timer, weather location and units, 12/24 h clock, the heading strip's north, brightness. Switching, duplicating, resetting or deleting a profile never deletes notes. Each notes widget shows one named list; the defaults are "Bench" (Workbench) and "To-do" (Desk and Roam), and the wearer can add lists.

| Profile (MVP) | Theme | Follow | Layout |
|---|---|---|---|
| **Workbench** | Aegis | Lazy | Timers bottom-centre, notes/checklist left, clock top-left, battery top-right |
| **Desk** | Phosphor | Room-pinned | Clock top-left, timers (Pomodoro) top-right, notes right, battery bottom-left |
| **Roam** | Neon Fault | Lazy | Heading strip top-centre, clock top-left, weather top-right, checklist bottom-left, battery bottom-right |

**Saving.** Every change saves automatically; there is no save button. Shipped defaults are never modified: the first arrangement change to a default writes a user copy on the headset that takes its place in the picker under the same name. "Reset" discards that copy and restores the shipped arrangement. The wearer can also duplicate, rename and delete profiles. Ticking a checklist item or editing a note changes shared content, not the profile.

### 6.6 Controls (controllers)

- **Menu button (left controller):** toggle edit mode.
- **Left thumbstick click:** switch to the next profile, in any mode; the profile name shows briefly in the centre zone.
- **Right thumbstick click:** recentre the HUD in front of the wearer.
- **Normal mode:** the ray appears only when a controller is pointed at a widget; trigger presses widget buttons.
- **Edit mode:** slots are outlined and widgets dim. Moving is click-to-move: press MOVE on a widget, then PLACE HERE or SWAP on a target slot (slots where it does not fit say so). REMOVE clears a slot; empty slots show ADD with the widgets that fit. A settings panel appears in the centre with: profile picker with duplicate/rename/delete/reset, theme picker, follow mode, distance, size, dead zone, brightness, and toggles for 12/24 h, °C/°F, sound and effects. Grip-dragging widgets and a backplate opacity control are later refinements.

## 7. Technical design

### 7.1 Stack

- Unity 6.3 LTS (6000.3.x), URP, Android/IL2CPP/ARM64, Vulkan.
- Unity Mixed Reality template as the starting project: OpenXR, OpenXR: Meta, XR Interaction Toolkit 3.x, AR Foundation.
- uGUI + TextMeshPro in world space.
- Newtonsoft JSON (`com.unity.nuget.newtonsoft-json`), UnityWebRequest, Unity Test Framework.
- Deliberately not used until needed: DI containers, UniTask, reactive libraries, tween libraries, Meta XR SDK, paid assets.

### 7.2 Code layout

```
Assets/Hud/
  Core/      Hud.Core      plain C#: models, JSON schemas, slot layout maths, timer logic,
                           weather parsing, follow-smoothing maths, profile/theme stores
  Runtime/   Hud.Runtime   HudBootstrap, HudRig (follow modes), SlotLayout, UiKit, ThemeApplier,
                           Widgets/ (one file per widget), EditMode, SettingsPanel
  Editor/    Hud.Editor    BuildScript (batch-mode Android build), setup checks
  Tests/     Hud.Tests     EditMode tests for Core
Assets/Hud/Resources/hud/    themes/*.json, profiles/*.json, fonts/*.ttf
Assets/Hud/PlayTests/        scene smoke tests that also save pictures to Logs/shots
Assets/Scenes/Hud.unity      generated by HudSceneBuilder from the template rig prefab
tools/                       test.sh, build.sh, deploy.sh, scene.sh, screenshot.sh
```

### 7.3 Design rules

- **The HUD is built from code at startup.** The scene holds only the XR rig and a bootstrap object. This keeps changes reviewable in git and avoids scene merge conflicts.
- **One source of truth each:** `WidgetRegistry` for which widgets exist; `ThemeTokens` for every colour, font and timing; `UiKit` for creating panels, labels, bars and buttons; `SlotLayout` for where slots are.
- **Adding a widget** = one class deriving from `WidgetBase` plus one registry line. **Adding a theme** = one JSON file (plus a font file if new).
- **Logic lives in `Hud.Core`** with no scene access, so it is unit-tested without a headset.
- **Time-based state uses wall-clock time**, never accumulated frame time, so timers survive pause and sleep.
- **Files stay under about 300–400 lines**, split by responsibility. Shared code is extracted on the third real repetition, not before.

### 7.4 Data and privacy

- All data stays on the headset. The only network call in the MVP is to Open-Meteo, sending the chosen coordinates.
- Later integrations that need tokens (GitHub) store them only on the headset, never in the repo.

## 8. Build phases

| Phase | Outcome | Done when |
|---|---|---|
| **0. Docs and repo** | PRD, README, CLAUDE.md, licence; public GitHub repo | Owner has reviewed the PRD; repo is pushed |
| **1. Toolchain proof** (gate) | Unity installed on Linux; template project in the repo; command-line build and install | Owner sees passthrough, tracked controllers and a readable test label on the headset |
| **2. HUD foundation** | Rig with three follow modes, slots, UI kit, theme tokens, profile store, widget base; clock widget | Clock shows in Aegis, follows the head comfortably; Core tests pass |
| **3. Widgets** | Timers, battery + session, notes/checklist, weather, heading strip | All six widgets show live data on the headset |
| **4. Themes and profiles** | Neon Fault and Phosphor; three default profiles; live switching; user saves | Switching theme or profile restyles everything without restart |
| **5. Edit mode** | Drag between slots, add/remove widgets, settings panel | A rearranged layout survives an app restart |
| **6. MVP polish** | Theme animations, pause/focus handling, performance pass, screenshots | 72 Hz held in passthrough; `v0.1.0` APK released |

If Phase 1 fails on Linux, work stops and the owner chooses between running Unity on another computer or revisiting the approach.

**Progress (2026-12-29).** Unity 6000.3.31f1 builds the APK on Linux from the command line (55 MB, about 8 minutes). Phases 2 to 5 are implemented and pass 278 logic tests and 3 scene tests. At the owner's request the build went ahead before a headset was connected, so the on-headset half of Phase 1 (passthrough visible, controllers tracked, text readable) and every on-headset check in later phases are still open. Phase 6 has not started.

## 9. Verification

- **Unit tests** (`tools/test.sh`): layout maths, timer logic, JSON round-trips, weather parsing, follow smoothing.
- **Build and deploy** (`tools/build.sh`, `tools/deploy.sh`): batch build, `adb install`, launch, log check.
- **On-headset checklist** at the end of each phase, performed by the owner: what should be visible and what to try.
- **Scene smoke tests** (`tools/test.sh PlayMode`): load the real scene without a headset, build every profile and theme, and save pictures to `Logs/shots/` for layout review.
- **Screenshots over adb** for developer review, once a headset is connected.

## 10. After the MVP

In rough priority order:
1. GitHub PR and CI status widget (personal access token).
2. PC companion service over the local network: CPU/GPU/RAM, build status, media controls.
3. Hand tracking: pinch to interact, palm gesture for edit mode.
4. Three more themes; user-editable theme colours.
5. Home Assistant / MQTT panel; 3D-printer progress.
6. Calendar agenda through a web API.
7. Camera and depth tools: QR scanner, tape measure, level.
8. Timer alarms that sound while the app is closed or the headset is asleep; room-pinned placement remembered across restarts.
9. Phone notifications through an Android companion.
10. Store submission.

## 11. Decisions made on the owner's behalf

These were chosen by the developer and can be changed on review:

- HUD built from code rather than arranged in the Unity editor.
- Themes and profiles as JSON files.
- Minimal dependency list (§7.1).
- Which three themes and three profiles ship first, and their layouts (§6.4, §6.5).
- Eight slots with a clear centre; one widget per slot.
- Open-Meteo for weather, with a manually set location.
- Heading strip relative to a wearer-set north.
- Notes typed with the system keyboard.
- Timers widget shows one active timer at a time; timers run at app level and alert late (not at the exact moment) if the app was not running.
- Profiles hold arrangement only; notes, weather location and preferences are shared across profiles.
- Automatic saving; edited defaults are replaced by a user copy until reset.
- Widgets are limited to the slot sizes they support.
- Room-pinned placement is per session; thumbstick clicks switch profile and recentre.
- MIT licence.

## 12. Risks

| Risk | Effect | Response |
|---|---|---|
| Unity on Linux cannot build or run correctly for Quest | Blocks everything | Proven first in Phase 1; fallback is another computer |
| Development machine has 13 GB RAM and integrated graphics | Slow or failing builds | Batch-mode builds, other apps closed; keep the project small |
| No headset preview from the editor | Slow iteration | Logic in tested plain C#; fast scripted build-and-deploy; adb screenshots |
| HUD feels uncomfortable | Product fails its purpose | Lazy follow by default; adjustable distance, dead zone and brightness; test early in Phase 2 |
| Text unreadable over busy backgrounds | Widgets unusable | Opaque backplates, minimum text size, opacity control |
| System windows do not coexist with the app | Weakens the desk use case | Tested in Phase 1; PC companion later reduces the need |
