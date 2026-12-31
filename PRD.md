# Quest 3 HUD: Product Requirements Document

Status: MVP built and overhauled as a curved visor, not yet tested on a headset · Last updated: 2026-12-30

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
- Phone notifications, calendar, smart-home data. (The PC companion app and a first Android companion moved into scope on 2026-12-30; see §11 and the section after it.)
- Hand tracking, voice control.
- Camera-based tools other than the Scan mode and the QR reader used once for pairing with the PC companion (OCR, measuring, general QR scanning).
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
- **Passthrough is video**, so dark backing behind text reads well. Passthrough costs about 17% GPU and 14% CPU headroom.
- **Camera frames.** OpenXR: Meta 2.5 gives AR Foundation image capture (CPU and GPU) once "Camera Image Support" is enabled on the passthrough camera feature. It needs Horizon OS v74 or later and the `horizonos.permission.HEADSET_CAMERA` permission, asked at run time. Frames are 1280x960 by default, narrower than the view, 20 to 40 ms behind. Unity cannot read or restyle the passthrough layer itself. *Unverified* on a headset.
- **On-device models.** Sentis runs on the main thread with no NPU on Quest, so inference is sliced over frames. Speed is *unverified*.
- **Device data available:** time, headset battery, head pose, and (*unverified* on a headset) CPU and GPU load, memory, storage, network byte totals and battery temperature. No per-chip temperature is available, only the battery's. **Not available or not reliable on the headset itself:** true compass heading, GPS location, step data, other apps' notifications or media, calendar. Controller battery is unreliable. A paired Android phone lends compass heading, GPS location and step count, plus its own battery and signal (*unverified* on hardware).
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

### Curving the HUD

The first build was eight flat panels. The visor overhaul considered four ways to curve it (design: `docs/superpowers/specs/2026-12-29-curved-visor-design.md`).

| Approach | For | Against |
|---|---|---|
| **Bend in the shader (chosen)** | Widgets lay out flat; moving elements stay correct with no extra work | Two forked shaders and a custom ray-caster to maintain |
| Bend vertices on the CPU | Stock shaders | Every moving element must be re-bent when it moves |
| Flat facets with curved rails across them | Cheapest; was the fallback | Readouts stay flat tiles |
| Render to a texture on a curved mesh | One curve for everything | Softens small text (rejected) |

**Chosen: bend in the shader**, by the project owner.

## 6. Product design

### 6.1 The HUD

```
    ╭──────────────────╴  ╶──────────────────╴  ╶──────────────────╮
    │ 15:22                  W · NW · N                  18°C    │
      Tue 29 Dec               310°                     Cloudy
      98%

    │ TO-DO                                                      │
    │ ☐ Reply to messages       (centre kept clear)              │
    │ ☐ Drink some water                                         │

    │ 82%                          04:32                         │
    ╰──────────────────╴  ╶──────────────────╴  ╶──────────────────╯
```

- The HUD is **one curved visor** about 1 m from the wearer: part of a sphere, bent in the shader. Its **curve radius** is a setting shared by all profiles (0.6 to 1.0 m, default 0.8; lower curves more). The centre line sits 10° below the horizon.
- Thin **rails** frame it: a brow across the top, a sill across the bottom and an upright on each side, broken between sections. A rail is bright beside a section in use and faint beside an empty one. A level or pair of uprights with nothing in it is not drawn.
- **Nine sections**: eight for widgets (top-left, top-centre, top-right, left, right, bottom-left, bottom-centre, bottom-right) and a **centre** that holds no everyday widgets. It is reserved for emergency alerts and later tool overlays. The settings panel also uses the middle of the view during edit mode.
- A section holds **groups** of widgets. A group moves as one unit. Several widgets can share a section: corners and sides stack them, the top-centre and bottom-centre strips lay them in a row.
- Sections have three forms: **corner** (four), **edge** (left, right) and **strip** (top-centre, bottom-centre). Each widget declares which forms it has a layout for and the least room it needs in each. Text is never shrunk: if a widget does not fit, edit mode says there is no room.

| Widget | Corner | Edge | Strip |
|---|---|---|---|
| Clock, battery, weather | yes | yes (corner layout) | yes |
| Timers | yes | yes (tall gauge) | yes |
| Notes | yes | yes | no |
| Heading | no | no | yes |
| Resources | yes | yes | yes |
| Location, Motion, Phone (need a paired phone) | yes | yes (corner layout) | yes |

**Alerts** come in two kinds.
- A **notice** is routine (for example the profile name after a switch). It shows briefly under the top strip.
- An **emergency** (a timer ending) takes a centre layer that is flat and rigidly head-locked, visible in every follow mode, with sound and haptics. It stays until acknowledged or for the theme's alert time (8 s), then remains as a line under the top strip until acknowledged. Emergencies queue, and a notice never replaces one.
- A warning that is not an emergency (low battery, a timer about to end) recolours its own readout in place.

### 6.2 Follow modes

| Mode | Behaviour | Default for |
|---|---|---|
| **Sway** | Head-locked with a little play: small head movements leave the visor still, larger ones drag it along slightly late, and it settles back. It never rolls. | Roam, Workbench, new settings |
| **Lazy follow** | HUD stays put until the head turns past a dead zone (30° by default), then eases to re-centre. Pitch follows the same way. | none (opt-in) |
| **Locked** | HUD is fixed to the head with no play. | none (opt-in) |
| **Room-pinned** | HUD stays where it was placed in the room; a button recentres it. | Desk |

The follow mode is stored per profile. Sway strength (Off, Low, Medium, High), the lazy dead zone and ease time, distance and size are adjustable in settings. Size is capped so that no section leaves the comfortable field of view.

Sway holds still while a controller ray is on the HUD, so a button does not drift from under it, and during edit mode. Turning **Effects** off makes sway a rigid lock.

Room-pinned placement lasts for the session only. On app start, or when the right thumbstick is clicked, the HUD is placed in front of the wearer. Remembering a physical spot across restarts (spatial anchors) is not in the MVP.

### 6.3 Widgets (MVP)

Every widget shows a compact glanceable state: one large value with muted captions, aligned to its section's outer edge. A widget drops secondary items rather than cutting text short.

| Widget | Shows | Interaction | Data |
|---|---|---|---|
| **Clock** | Time, weekday, date; 12/24 h | none | Device clock |
| **Timers** | One active timer: countdown, stopwatch or Pomodoro (25/5 by default), with progress gauge. Emergency alert (§6.1) when it ends. | Start, pause, reset, pick preset (1, 5, 10, 25 min), switch mode | Wall-clock time; runs as an app-level service (see below) |
| **Battery + session** | Headset battery percentage and bar, charging state, time since app start where there is room. Alert colour and "Low battery" under 20%. | none | Device |
| **Notes / checklist** | One named list, as many lines as fit, with pages for the rest; long lines wrap onto two rows. Each line is a plain note or a tick-box item. | Tick/untick with the ray; add or edit a line with the system keyboard (saving it empty deletes it); clear done; turn pages | Named lists stored on the headset, shared by all profiles (see §6.5) |
| **Weather** | Current temperature and condition; where there is room, today's high/low, wind and chance of rain. Shows the age of stale data. | Set location (name search) on the widget; units in settings. With a paired phone it follows the phone's position, says "Phone location", and refetches after a move of more than 2 km | Open-Meteo (no API key); refreshed every 15 min |
| **Heading strip** | Game-style compass bar with tick marks and cardinal letters, scrolling as the head turns. | "Set north" to the current facing direction; with a paired phone, "Align" to its compass | Head yaw relative to north (the headset has no reliable compass): set by hand, aligned to the phone, or corrected from the direction of walking. The source is captioned |
| **Resources** | Load (CPU, GPU), memory, storage, network speed and battery temperature, each as a figure and a gauge or trace; readings over their limit are marked by a mark as well as colour | Skin (Bars, Dials or Trace) and which readings show, in edit mode (Options) | Device readings, once a second (§4, `docs/resource-feed.md`) |
| **Location** | The phone's coordinates, altitude and accuracy | none | Paired phone (`docs/phone-feed.md`) |
| **Motion** | Speed and today's steps | none | Paired phone |
| **Phone** | The phone's battery, network and signal bars | none | Paired phone |

Without a phone these three say "No phone"; a value that is unknown or older than 5 s shows as "--". None of them has been tried on hardware.

**Timers run at app level, not inside the widget.** A running timer keeps going and still alerts when the wearer switches to a profile without a timers widget, and its state survives pause, sleep and app restart. In the MVP, a timer that ends while the headset is asleep or another app is in front alerts as soon as this app is visible again, marked as overdue. Sounding an alarm at the exact moment while the app is not running (Android alarm or notification) is a later item.

### 6.4 Themes

A theme is a JSON file of design tokens: colours, fonts, type sizes, rail shape, text halo and patch, control sizes, dialog shape and motion timings. Widgets read tokens only. Themes are original designs.

The look is **etched glass**: rails, ticks and brackets, with readouts drawn straight on the glass. There are no cards or borders on everyday readouts. Text stays legible over a real room in two ways:
- a dark outline around every glyph, and
- a soft-edged dark patch that hugs each piece of text. Its opacity is a theme token and rises when the **bright room** setting is on.

Opaque plates are used only for dialogs: the settings panel and the centre alert.

The HUD should read as light inside a helmet. Theme tokens also set these effects, all drawn by the HUD's own shaders and geometry, with no full-screen post-processing:
- **glow** around text and shapes, and **emission**: bright pixels add light instead of covering the room,
- display texture: **scanlines**, **grain** and colour **fringe** toward the rim,
- a brief **pulse** on events, which surges brightness and can shift slices,
- the visor: tinted **glass**, a helmet **rim** (none, light or heavy) and drifting **motes** near the edge.

| Theme (MVP) | Mood | Primary / live / text / alert | Font (Google Fonts, OFL) | Rails and controls |
|---|---|---|---|---|
| **Aegis** | Calm tactical visor | `#8FD6D0` / `#F2B65A` / `#E6F4F1` / `#FF6A4D` | Chakra Petch | Tapered rails with a second line; rounded |
| **Neon Fault** | Street hacker | `#EE8CFF` / `#FFC247` / `#F8EEFC` / `#FF5A52` | Rajdhani | Heavy, lopsided rails with wide breaks; notched |
| **Phosphor** | Retro terminal | `#72F29C` / `#FFC04D` / `#BFFFD2` / `#FF6B4A` | IBM Plex Mono | Square-cut rails with a degree scale; square |
| **Iron Vigil** | Heavy gothic-industrial green visor | `#A6E05A` / `#FFB347` / `#E8F2D0` / `#FF4A3A` | IBM Plex Mono | Heavy rails with a degree scale; notched; heavy helmet rim, strong scanlines and grain |
| **Brass Survey** | Amber explorer visor | `#F0A848` / `#7FD8D2` / `#FBEBD0` / `#FF5A48` | Chakra Petch | Tapered rails with a degree scale; rounded; heavy helmet rim, light texture |

Each theme has one hue family. The warm **live** colour marks only running or selected things; the alert colour only alerts. Where the primary hue is already warm, as in Brass Survey, the live colour is cool instead.

Entrances draw the rails first and then the sections, with per-theme timing, in the style of the theme's `enter` token: **Fade**; **Sequence** (bars, dials and traces refill from empty); **Glitch** (a brief sideways jolt with the pulse's slice shift); **TypeOn** (text types on). They are skipped when Effects is off.

Later themes: **Blueprint** (white-on-blue maker drawings, self-drawing strokes), **Quiet Glass** (high-legibility, soft pills, Atkinson Hyperlegible).

Rules for all themes: no text under 14 units (about 14 mm at 1 m); controls at least 30 units high; no constant blinking; motion effects are brief and event-driven, standing textures stay faint over text, and every effect can be turned off; a global brightness control scales all themes.

### 6.5 Profiles

A profile is a JSON file holding **arrangement only**: name, theme id, follow mode and its settings, a list of widget groups with the section of each, and per-widget view options (for example which notes list a notes widget shows, or the default timer mode).

The file format is **version 2**. A version 1 file (one widget per slot) loads as one group per slot and is backed up to `.v1.bak` before it is first overwritten. Unknown sections and widgets are not shown and never fail the file.

**Content and preferences are shared across profiles** and stored separately: notes lists, the running timer, weather location and units, 12/24 h clock, the heading strip's north, brightness, bright room, curve radius, sound, effects and the four effect levels (glow, display texture, glass, motes). **Use phone location** and **Use phone north** (both on by default) and the north set on the strip stay on the headset and are not synced. Switching, duplicating, resetting or deleting a profile never deletes notes. Each notes widget shows one named list; the defaults are "Bench" (Workbench) and "To-do" (Desk and Roam), and the wearer can add lists.

| Profile (MVP) | Theme | Follow | Layout |
|---|---|---|---|
| **Workbench** | Aegis | Sway | Clock top-centre, battery top-right, notes left, resources right, timers bottom-centre |
| **Desk** | Phosphor | Room-pinned | Clock top-centre, timers (Pomodoro) top-right, notes right, battery bottom-left |
| **Roam** | Neon Fault | Sway | Clock and battery (one group) top-left, heading top-centre, weather top-right, checklist left |

**Saving.** Every change saves automatically; there is no save button. Shipped defaults are never modified: the first arrangement change to a default writes a user copy on the headset that takes its place in the picker under the same name. "Reset" discards that copy and restores the shipped arrangement. The wearer can also duplicate, rename and delete profiles. Ticking a checklist item or editing a note changes shared content, not the profile.

### 6.6 Controls (controllers)

- **Menu button (left controller):** toggle edit mode.
- **Left thumbstick click:** switch to the next profile, in any mode; outside edit mode its name shows briefly under the top strip.
- **Right thumbstick click:** recentre the HUD in front of the wearer.
- **Y button (left controller):** switch to the next visor mode (§6.7).
- **Left thumbstick, tilted:** opens the mode menu, a ring of choices above the stick: Standard, Scan, Tracking, and Thermal and Night vision (both greyed, coming soon). Tilt toward a choice and let go to pick it. Letting go on the current choice or a greyed one does nothing. Tracking is greyed until Highlight mode is built.
- **Right thumbstick, tilted:** opens the profile menu in the same way, with up to 8 profiles.
- **Menus** in Settings sets each stick to Modes, Profiles or Off; it is kept on the headset and not synced. Both menus are shut during an alert, and the mode menu in edit mode.

The template rig's stick locomotion (move, turn, teleport) is removed: the HUD never used it and it would fight the menus.
- **Right trigger, held, in Scan mode:** scan the locked object.
- The menu button and the right thumbstick click also **acknowledge** an alert.
- **Normal mode:** trigger presses widget buttons. Each controller and each tracked hand has a pointer: a ray that runs solid all the way to the control it is on, and a small dot that marks where it meets the visor glass, anywhere on the HUD. The dot stays the same apparent size at any distance, is fainter on bare glass than on a control, and shrinks while pressing. Pointed away from the HUD, the ray is only a short faint stub.
- **Feedback:** a light tick when the ray enters a control and a firmer pulse on press (controllers only). **Haptics** in Settings switches both off; it is kept on the headset and not synced.
- **Controllers shown:** Meta's own Touch Plus models, with the printed button labels; buttons, triggers and sticks move, and a small glow marks each control a thumb or finger rests on. The models are Meta's files, fetched by `apps/vr/tools/fetch-meta-controllers.sh` and never committed; without them a generic controller is shown.
- **Hands:** when the controllers are put down, tracked hands are drawn in translucent grey with a light outline, and point and pinch at the HUD with the same ray and dot. The shortcuts above stay on the controllers.

**Edit mode** works on groups. Widgets dim and each widget section gets corner brackets, its name and its controls.
- **Add** puts a widget that fits into the section as a new group.
- Selecting a group offers **Move**, **Earlier** / **Later** (order within the section), **Split** (the last widget becomes its own group) and **Remove**. A group whose widget has options (such as Resources) also offers **Options**, which lists those options in place of the group's actions.
- After **Move**, each other section offers **Place here** or **Join** (merge into a group there), or says why not.

**Settings** appear in the middle of the view during edit mode, as a titled panel of nine short pages with a page indicator and **Previous**, **More** and **Done**. Numbers are set with a slider (drag with the ray, or step with its **-** and **+**).
- **Profile:** profile (with duplicate, rename, and reset or delete) and theme.
- **Motion:** follow mode, sway strength or lazy dead zone and ease time, distance, size.
- **Display:** curve radius, brightness, bright room.
- **Effects:** effects, then glow, display texture, glass and motes, each **off**, **low** or **full** (full by default; motes low). Turning **Effects** off turns them all off.
- **General:** sound, 12/24 h, °C/°F.
- **Scan** and **PC**: the server and pairing settings.
- **Logs**: detailed logging, this session's latest entries with a warnings or errors filter, **Mark** to flag a moment, and clearing old sessions.
- **Phone**: pairing (by camera or typed code), reconnect, forget, **Use phone location** and **Use phone north**.

Free-form dragging, a layer tree and nested groups are not in this version.

### 6.7 Visor modes and the Scan mode

The visor has one active **mode**. **Standard** is the HUD as described above. A mode adds an overlay in a flat, head-locked layer and may use the camera; the app always starts in Standard. Edit mode and emergency alerts suspend a mode's overlay. Adding a mode that only draws an overlay is one file plus one registry line; a mode that draws the camera image will also need a layer behind the HUD. Full design: `docs/superpowers/specs/2026-12-29-scan-visor-design.md`.

**Scan mode** identifies real objects.
- A reticle sits in the centre. An on-device detector (about 80 everyday classes) brackets what it finds. The object under the reticle locks and shows its label.
- Holding the right trigger on a locked object fills a scan bar (about 1.5 s). The **readout** then shows the label, confidence and distance when known.
- **Deeper scan (optional).** If the wearer has set a server (any OpenAI-compatible endpoint, such as Unsloth Studio on a home server), a crop of the object is sent to it and the readout gains a name, category, summary and a few detail lines.
- **Catalog.** A scan can be saved with its picture and looked up later in a logbook; entries can be deleted.
- The camera and detector run only while Scan mode is on.

**Highlight mode** marks what the headset recognises. Design: `docs/superpowers/specs/2026-12-31-highlight-mode-design.md`.
- Every recognised person and everyday object in the camera's view gets corner brackets with its class name, and its distance when the depth data gives one. Nothing is aimed or pressed.
- The marks are pinned in the room, not on the screen, so they stay on their targets when the wearer turns their head. They are the one overlay that is not head-locked.
- People and animals have a warmer colour and a heavier line than objects. At most 8 marks show at once, living things first.
- The camera sees less than the wearer does, so things at the edge of view are not marked. The wearer's own hands are not marked.
- The mode says "person" and never who. It stores, sends and logs no picture.
- Scan and Highlight share one on-device detector, YOLO11n (Ultralytics, AGPL-3.0; see `apps/vr/Assets/Hud/Licenses/`).
- Later: marks that follow the exact shape of a thing, motion prediction for walking people, and Scan mode using the same marks.

Later modes (a thermal-style and a night-vision-style look) would draw the camera image through a shader; the headset has no thermal sensor. Both already have greyed "coming soon" slots in the mode menu.

## 7. Technical design

### 7.1 Stack

- Unity 6.3 LTS (6000.3.x), URP, Android/IL2CPP/ARM64, Vulkan.
- Unity Mixed Reality template as the starting project: OpenXR, OpenXR: Meta, XR Interaction Toolkit 3.x, AR Foundation.
- uGUI + TextMeshPro in world space.
- Newtonsoft JSON (`com.unity.nuget.newtonsoft-json`), UnityWebRequest, Unity Test Framework.
- Sentis (`com.unity.ai.inference`) for the Scan mode's on-device detector.
- Deliberately not used until needed: DI containers, UniTask, reactive libraries, tween libraries, Meta XR SDK, paid assets.

### 7.2 Code layout

Paths in this document are relative to the Unity project, which lives in `apps/vr` in the monorepo (§11).

```
Assets/Hud/
  Core/      Hud.Core      plain C#: visor surface, sections, sway and follow maths, profiles and
                           group editing, theme tokens, timer, notes and weather logic, stores
  Runtime/   Hud.Runtime   HudApp, HudRig, HudFollow, WidgetHost, AlertOverlay, EditMode,
                           SettingsPanel; Ui/ (element factory), Visor/ (rails, materials,
                           mesh subdivision, ray-caster), Widgets/, Services/
  Editor/    Hud.Editor    BuildScript (batch-mode Android build), scene builder
  Tests/     Hud.Tests     EditMode tests for Core
Assets/Hud/Resources/hud/    themes/*.json, profiles/*.json, fonts/*.ttf, shaders/
Assets/Hud/PlayTests/        scene smoke tests that also save pictures to Logs/shots
Assets/Scenes/Hud.unity      generated by HudSceneBuilder from the template rig prefab
tools/                       test.sh, build.sh, deploy.sh, scene.sh, screenshot.sh
```

Every section is a flat canvas on one plane. Forked text and image shaders (`Hud/Visor Text`, `Hud/Visor UI`) bend each vertex onto the visor with the same formula as `VisorSurface.Bend`, and `VisorRaycaster` maps controller rays back to the flat layout. If a shader cannot load, the HUD is drawn flat.

### 7.3 Design rules

- **The HUD is built from code at startup.** The scene holds only the XR rig and a bootstrap object. This keeps changes reviewable in git and avoids scene merge conflicts.
- **One source of truth each:** `WidgetRegistry` for which widgets exist; `ThemeTokens` for every colour, font, size and timing; `Ui` for creating text, lines, gauges and controls; `SectionLayout` for where sections are; `VisorSurface` for how the plane bends.
- **Adding a widget** = one class deriving from `WidgetBase` plus one registry line with its minimum size per form. **Adding a theme** = one JSON file (plus a font file if new).
- **Widgets draw no cards or borders.** They align to their section's outer edge and take spacing from the theme.
- **Logic lives in `Hud.Core`** with no scene access, so it is unit-tested without a headset.
- **Time-based state uses wall-clock time**, never accumulated frame time, so timers survive pause and sleep.
- **Files stay under about 300–400 lines**, split by responsibility. Shared code is extracted on the third real repetition, not before.

### 7.4 Data and privacy

- All data stays on the headset, with three exceptions the wearer sets up: a paired PC companion (§11) holds a synced copy of profiles, notes, timer, weather place, preferences and saved scans on that computer; Open-Meteo receives the chosen coordinates, and the Scan mode's optional server receives a cropped picture of each scanned object. With no server set, no image leaves the headset.
- Highlight mode uses the camera on the headset only: it stores, sends and logs no picture, and never identifies a person.
- A paired Android phone holds a synced copy of profiles, notes, timer, weather place and preferences, not scans. Its location and other readings are held on the headset in memory only, never stored, forwarded or logged; the one exception is that the weather request to Open-Meteo carries the phone's position rounded to 2 decimals while the weather follows the phone. The phone link runs on local addresses and is **not encrypted**. Untested on hardware.
- The headset keeps a session log for finding faults: app events (such as mode, profile and link changes and button presses), the scanner's lock changes with the detector's class names, speeds, warnings and errors, and Unity's own log lines. The app puts no picture, secret or pairing data, location, note text, message body or address into it. It is kept in the app's data folder on the headset, where it can be read over USB, and only the newest 10 sessions stay. The app sends it nowhere.
- Saved scans, their pictures and the server key are kept in the app's internal no-backup storage on the headset, apart from other settings and out of cloud backup. The key is sent only to the server it was typed for.
- Plain HTTP is accepted only for a local IP address; named servers need https. On another network the same private address is someone else's machine, so the server should be switched off away from home.
- Later integrations that need tokens (GitHub) store them only on the headset, never in the repo.
- The link to a paired PC uses a secret exchanged by QR code, proves it with a signed handshake without sending it, and runs only on local addresses. Traffic on the local network is not encrypted in the first version. AI provider keys stay on the PC and are never sent to the headset.

## 8. Build phases

| Phase | Outcome | Done when |
|---|---|---|
| **0. Docs and repo** | PRD, README, CLAUDE.md, licence; public GitHub repo | Owner has reviewed the PRD; repo is pushed |
| **1. Toolchain proof** (gate) | Unity installed on Linux; template project in the repo; command-line build and install | Owner sees passthrough, tracked controllers and a readable test label on the headset |
| **2. HUD foundation** | Rig with three follow modes, widget positions, UI kit, theme tokens, profile store, widget base; clock widget | Clock shows in Aegis, follows the head comfortably; Core tests pass |
| **3. Widgets** | Timers, battery + session, notes/checklist, weather, heading strip | All six widgets show live data on the headset |
| **4. Themes and profiles** | Neon Fault and Phosphor; three default profiles; live switching; user saves | Switching theme or profile restyles everything without restart |
| **5. Edit mode** | Move groups between sections, add/remove widgets, settings panel | A rearranged layout survives an app restart |
| **6. MVP polish** | Theme animations, pause/focus handling, performance pass, screenshots | 72 Hz held in passthrough; `v0.1.0` APK released |

If Phase 1 fails on Linux, work stops and the owner chooses between running Unity on another computer or revisiting the approach.

**Progress (2026-12-29).** Unity 6000.3.31f1 builds the APK on Linux from the command line (55 MB, about 8 minutes). Phases 2 to 5 are implemented. At the owner's request the build went ahead before a headset was connected, so the on-headset half of Phase 1 (passthrough visible, controllers tracked, text readable) and every on-headset check in later phases are still open. Phase 6 has not started.

**Visor overhaul (2026-12-29).** The curved visor, sections, groups, sway, the etched-glass look and group editing are implemented and pass 378 logic tests and 6 scene tests. It has **not been tested on a headset**, and the APK has not been rebuilt since.

**Scan mode (2026-12-29).** Visor modes, the Scan mode (YOLOX-Tiny through Sentis, camera frames through AR Foundation, depth distance), the optional server description, the catalog and the Scan settings page are implemented and pass 608 logic tests and 20 scene tests, including the real detector on a test photo. The camera, permissions, detector speed, bracket alignment, depth and the server round trip have **not been tested on a headset**.

**Resource monitor (2026-12-30).** A Resources widget (skins Bars, Dials and Trace; readings chosen in edit mode) and the resource feed behind it, read once a second inside the headset app. It is implemented, but **not tested on a headset**. Open questions there: whether CPU and GPU report on a 0 to 100 scale, whether Horizon OS reports temperature, the speed readings, the cost at 72 Hz, and readability. Details in `docs/resource-feed.md`.

## 9. Verification

- **Unit tests** (`tools/test.sh`): visor surface and section maths, sway and follow, profile migration and group editing, timer logic, JSON round-trips, weather parsing.
- **Build and deploy** (`tools/build.sh`, `tools/deploy.sh`): batch build, `adb install`, launch, log check.
- **On-headset checklist** at the end of each phase, performed by the owner: what should be visible and what to try.
- **Scene smoke tests** (`tools/test.sh PlayMode`): load the real scene without a headset, build every profile and theme, move a group in edit mode, check that a ray hits a bent button, and check that a notice does not replace an alert. Pictures go to `Logs/shots/`:
  - `profile-<id>.png` and `visor-<id>-wide.png` (wider field of view) for each profile;
  - `theme-<id>.png` for each theme;
  - `edit-mode.png`, `edit-move.png`, `alert.png`.
- **Only a headset can show:** text sharpness through the forked shaders in stereo, whether the curve reads, sway comfort while walking, ray accuracy at the edges, contrast over bright rooms, and 72 Hz.
- **Screenshots over adb** for developer review, once a headset is connected.

## 10. After the MVP

In rough priority order:
1. GitHub PR and CI status widget (personal access token).
2. PC companion additions: CPU/GPU/RAM, build status, media controls; Mac and Windows builds; a documentation website. The Android companion's first version exists (untested on hardware); camera video, notifications, media, calendar, phone input and alarms are still later.
3. Hand tracking: a palm gesture for edit mode and the other shortcuts (pinch to interact is in, see §6.6); hands drawn around a held controller; the headset's own hand mesh.
4. Three more themes; user-editable theme colours.
5. Home Assistant / MQTT panel; 3D-printer progress.
6. Calendar agenda through a web API.
7. Camera and depth tools: general QR scanner, tape measure, level.
8. Timer alarms that sound while the app is closed or the headset is asleep; room-pinned placement remembered across restarts.
9. Phone notifications through an Android companion.
10. Store submission.

The **scanner tool** planned here is now the Scan mode (§6.7). Brackets pinned to things in the room are now the Highlight mode (§6.7). Later visor modes: thermal-style and night-vision-style looks over the whole view (greyed "coming soon" slots already exist in the mode menu); recognising an object scanned before.

Considered and deferred: **layers** (a layer tree over the groups). Groups are enough for now.

## 11. Decisions made on the owner's behalf

### Decided by the owner

- One curved visor, bent in the shader (§5).
- Groups of widgets assigned to sections, without a layer tree.
- Sway as the default follow mode; lazy, locked and room-pinned stay selectable.
- The centre stays mainly clear, for a reticle and emergency alerts.
- Scan mode: an on-device detector first, with an optional server the owner runs for richer descriptions, and a catalog of saved scans.

### Still open to review

These were chosen by the developer and can be changed on review:

- Scan mode controls: Y cycles the mode, held right trigger scans.
- The detector model and its 80 everyday classes; a 1.5 s scan time.

- HUD built from code rather than arranged in the Unity editor.
- Themes and profiles as JSON files.
- Minimal dependency list (§7.1).
- Which three themes and three profiles ship first, and their layouts (§6.4, §6.5).
- A sphere-patch visor with a tunable radius (default 0.8) and the centre line tilted 10° down.
- One canvas per section on a shared flat plane, so a moving heading tape does not re-batch every readout.
- Widgets kept within about ±26° of yaw, because a head-locked visor cannot be turned towards.
- Sway constants: play 1.5° yaw and 1.0° pitch, maximum lag 4° and 3°, all scaled by the strength setting.
- Two alert tiers: in place, and centre.
- Open-Meteo for weather, with a manually set location.
- Heading strip relative to a wearer-set north.
- Notes typed with the system keyboard.
- Timers widget shows one active timer at a time; timers run at app level and alert late (not at the exact moment) if the app was not running.
- Profiles hold arrangement only; notes, weather location and preferences are shared across profiles.
- Automatic saving; edited defaults are replaced by a user copy until reset.
- Widgets are limited to the section forms they have a layout for.
- Room-pinned placement is per session; thumbstick clicks switch profile and recentre; tilting a stick opens a radial menu (modes left, profiles right).
- MIT licence.

## 12. Risks

| Risk | Effect | Response |
|---|---|---|
| Unity on Linux cannot build or run correctly for Quest | Blocks everything | Proven first in Phase 1; fallback is another computer |
| Development machine has 13 GB RAM and integrated graphics | Slow or failing builds | Batch-mode builds, other apps closed; keep the project small |
| No headset preview from the editor | Slow iteration | Logic in tested plain C#; fast scripted build-and-deploy; adb screenshots |
| HUD feels uncomfortable | Product fails its purpose | Adjustable sway strength, distance, size and brightness; other follow modes; test on the headset first |
| Sway is close to the rigid head-locking Meta advises against (§4) | Discomfort | A deliberate exception, to be judged on the headset; lazy follow is one setting away |
| Text unreadable over bright or busy rooms, with no opaque backplates | Widgets unusable | Dark glyph outline, soft patch, bright room setting, minimum text size |
| Forked TextMeshPro and UI shaders drift from Unity's | HUD draws wrongly after an upgrade | Re-check both against the stock shaders on every Unity or TextMeshPro upgrade |
| Controller ray misses buttons on the curve | Controls unusable at the edges | One surface formula for drawing and ray-casting, with a scene test; check on the headset. Finger poke is ignored on the bent HUD |
| Detector too slow to hold 72 Hz, or the camera is unavailable | Scan mode unusable | Runs only in Scan mode, sliced over frames; measure on the headset first; smaller input or CPU backend as fallbacks |
| Camera frames lag or do not line up with the view | Brackets sit beside the object | Brackets are a guide only; the reticle and label carry the meaning; check on the headset |
| System windows do not coexist with the app | Weakens the desk use case | Tested in Phase 1; PC companion later reduces the need |

## 11. PC companion app

Added 2026-12-30. Design: `docs/superpowers/specs/2026-12-30-pc-companion-design.md`. Wire contract: `docs/companion/protocol.md`.

- **What it is.** A Linux desktop app (Electron; Mac and Windows later) in `apps/desktop` that pairs with the headset, edits profiles, notes and lists, the timer, weather place and preferences, browses and edits the Scan catalog, and supplies AI: it answers the headset's Scan description requests and has a chat assistant that can change the HUD.
- **Three ways in, one list of operations.** Everything the window can do is also a `hud` terminal command and an MCP tool, all generated from one operation list in `packages/core`.
- **Pairing.** The PC shows a QR code; the headset's Pair with PC screen reads it through the camera. An address and short code can be typed instead.
- **Sync.** Live and two-way over the local network while the HUD app is running. The newest edit to a document (a profile, a notes list, the timer, preferences, a scan) wins. The PC keeps a full copy, so edits made while the headset is off arrive when it reconnects.
- **Headset changes.** A link service, a pairing screen and mode, ids on note lists, notes and tags on saved scans.
- **Monorepo.** `apps/vr` (this Unity app), `apps/desktop`, `apps/android`, a placeholder `apps/docs`, shared `packages/schema`, `packages/core`, `packages/cli`.
- **Not in the first version.** Cloud sync and accounts, theme editing on the PC, encrypted local traffic, auto-update.

## Android companion app

Added 2026-12-30. Design: `docs/superpowers/specs/2026-12-30-android-companion-design.md`. Wire contract: `docs/companion/protocol.md`, section 12. **Untested on hardware**, both on a phone and on the headset.

- **What it is.** A native Android app in `apps/android` that pairs with the headset beside the PC, or without one.
- **What it lends.** Location, compass heading, steps, and the phone's battery and signal, only while shared from the app and, steps apart, only those the HUD's widgets need. Location is also withheld on a shared Wi-Fi network unless the owner allows it in the app. They feed the Location, Motion and Phone widgets, the heading strip's north and weather's automatic location (§6.3). Its hotspot gives the headset mobile data.
- **Config.** Active profile, preferences, notes, the timer and the weather place, synced both ways. Not the Scan catalog or profile layouts.
- **Later.** Camera video on a floating panel, notifications, media controls, calendar, the phone as keyboard or dictation mic, alarms that sound on the phone, encrypted traffic.

