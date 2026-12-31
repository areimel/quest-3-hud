# Event bus and persistent logging for the VR app — design

Status: **awaiting the owner's approval.** Nothing here is built.

## 1. Why

The owner ran the YOLO11n build on the headset: Scan works, but the lock-on is unstable. It jumps between objects, drops and re-locks, shakes or resizes, and the label changes. Nothing in the app records what happened:

- It writes about 50 scattered `Debug.Log` lines to Android's logcat, which is lost when the buffer rolls over.
- There is no record of locks, detector results or mode changes at all.
- Things that happen are announced through about 35 unrelated C# events on individual classes, so nothing can react to "a target was locked" or "the link came up" without reaching into that class.

The owner asked for two things and answered four questions about them:

1. **A persistent logging service**, reachable three ways: files on the headset pulled by a script, a viewer inside the headset, and a live stream to the PC companion. It records in every build, lean by default, with detailed traces behind a switch.
2. **A comprehensive event hook system**: one in-app typed event bus that logging, debugging and animations all subscribe to. Reactions are written in code. Theme-driven reaction tables and hooks outside the headset are not part of this work.

**Outcome:** after a headset session, one command pulls a file that says what the scanner did and why each lock changed, so the lock can be fixed from evidence.

## 2. Goals, non-goals, anti-goals

- **Goals:** one bus for app-wide announcements; a log that survives the session; three ways to read it; the scanner instrumented first; existing effect kicks driven by events.
- **Non-goals:** themeable reaction tables; forwarding events to the PC as hooks; replacing the existing class-level C# events; analytics or any upload beyond the paired PC.
- **Anti-goals:** a log that holds anything private; logging that costs visible frame time; a "bus" that every class must know about to do local wiring.

## 3. Approaches considered

- **A. Files only, no bus.** Add a file sink behind `Debug.Log` and more log lines in Scan. Smallest, but gives animations nothing and leaves lock reasons as free text.
- **B. Typed event bus with the logger as one subscriber (chosen).** Events are small typed structs; the logger, the effects and later features subscribe. One place announces, many react. More work up front, and it is what the owner asked for.
- **C. B plus events over the link and theme tables.** Rejected for now by the owner's answer (in-app bus only).

## 4. Rules that shape the design

- `apps/vr/CLAUDE.md` applies: logic in `Hud.Core` (no UnityEngine) with tests; files under about 300 to 400 lines; C# 9; wall-clock time.
- **Privacy.** The log folder must be readable over USB to be pulled, so the log **never** holds a secret, key, pairing data, QR text, location, phone message body, note text, picture, request body or server address. This is enforced by construction: events carry only typed fields (numbers, booleans, enums, ids, detector class names), and free text is capped. Existing messages keep their current content, which already follows these rules.
- **Cost.** Lean recording must not be visible in frame time: no allocation per frame, file writes on a background thread, detailed traces built only when the switch is on. Measured on the headset with the existing speed line (`DetectorSpeed`).
- The existing class events (`LinkPeer.Connected`, `CatalogService.Changed`, `HudInput.*`, `VisorEffects.Kicked`…) stay: they are local wiring. The bus is for app-wide announcements, published next to them at the source.

All paths below are under `apps/vr/Assets/Hud/` unless they start with `apps/`, `packages/` or `docs/`.

## 5. Part A — bus, logger, files, pull script, scanner instrumentation

### 5.1 Event bus — `Core/Events/`

```csharp
public interface IHudEvent { string Name { get; }  void Describe(LogFields into); }   // Name like "scan.locked"
public sealed class HudEvents {
  public IDisposable Subscribe<T>(Action<T> handler) where T : struct, IHudEvent;
  public IDisposable SubscribeAll(IHudEventSink sink);          // sink.On<T>(in T e): generic, so no boxing
  public void Publish<T>(in T e) where T : struct, IHudEvent;   // synchronous, main thread
}
```

- Events are small structs. A handler that throws is caught, logged once per handler, and does not stop the others. Subscribing or disposing during a publish is safe. `HudApp.Events` is created first in `Awake`.
- `LogFields` is the only way an event describes itself: `Num`, `Flag`, `Id` (cap 64), `Name` (cap 80). There is no free-form object, so nothing private can be attached by accident.
- **Event catalogue** (one file per area under `Core/Events/`, each a few structs):
  - **App:** started, paused/resumed, rebuilt, profile changed, theme changed, save failed.
  - **Input:** button pressed (which).
  - **Modes:** changed (from, to), suspended/resumed (edit or alert), failed.
  - **Alerts / edit:** alert raised and acknowledged (kind only), edit mode on/off.
  - **Scan:** target locked, target switched, target lost, scan started, cancelled (why), completed, describe started/finished (status), saved.
  - **Detector / camera:** result (detailed only), speed summary every 5 s, pass failed, detector stopped, model and work limit changed; camera opened, restarted, problem, permission answered.
  - **Link / phone:** link up/down (PC or phone), sync finished (count), paired/unpaired, phone feed stale/fresh (group names, never values).
  - **Widgets:** widget failed.
- **Publish sites:** `HudApp` (`Rebuild`, `SwitchProfile`, `OnApplicationPause`, `Flush`), `VisorModeHost` (`Set`, suspension, `Fail`), `AlertOverlay`, `EditMode`, `ScanMode`, `QuestCameraFeed`, `LinkConnection`/`LinkService`, `PhoneSensorService`, `WidgetHost`, `DetectorSpeedReadout` (work limit stepped, 5 s summary).
- **Reactions** — new `Runtime/HudReactions.cs`, the one place where events drive effects. It takes over three existing direct calls with identical behaviour: the theme-change kick (`HudApp.Rebuild`), the alert kick (`AlertOverlay`) and the scan-complete kick (`ScanOverlay`). `EntranceMotion`'s kick stays, because it is part of an entrance and not an event. This proves the bus drives animation and gives later reactions (haptics, sounds, Highlight marks) one home.

### 5.2 Why a lock changed — `Core/Scan/TargetLock.cs`

The four symptoms need the lock to say *why*. `TargetLock.Update` gains a result that the mode publishes:

```csharp
public enum LockChange { None, Kept, Acquired, Switched, Lost }
public enum LockReason { None, NoBoxNearAim, OverlapTooLow, ClassChanged, GraceExpired, Cleared }
public struct LockStep { public LockChange Change; public LockReason Reason; public float BestIou;
  public int SameClassBoxes, Boxes; public float MovedBy, ResizedBy; public long HeldMs; }
public LockStep Last { get; }
```

- `ClassChanged`: the box that best overlaps the old target has another class (the "label keeps changing" case).
- `OverlapTooLow`: same class, overlap under `SameObjectIou`.
- `MovedBy` / `ResizedBy`: the raw box's change against the smoothed one (the "shakes" case).
- **No behaviour change in this part:** the lock decides exactly as it does now. EditMode tests pin each reason.

### 5.3 Logger — `Core/Log/` and `Runtime/Log/`

- **Core:** `LogEntry` (time ms, level, area, event name, message, fields); `HudLog` static facade (`Info/Warn/Error(area, message)`, `Error(area, exception)`, `bool Detailed`); `LogBuffer` (ring of the last 500 entries, with warning and error counts); `LogLine` (entry to one JSON line and back, escaped, capped at 2 KB); `LogRetention` (pure: given the files' names and sizes, which to delete).
- **Runtime:** `HudLogService` (an `IHudService`, first in `HudServices.CreateAll`) subscribes to all events through `SubscribeAll`. It also captures Unity's own log (`Application.logMessageReceivedThreaded`), so package and engine errors land in the file too. `FileLogSink` writes on a background thread through a queue, flushing every second and on pause and quit. `ConsoleLogSink` keeps everything in logcat as today; a guard stops the capture from re-reading our own lines.
- **Files:** `<persistentDataPath>/logs/session-YYYYMMDD-HHMMSS.jsonl`, one JSON object per line. The first line is a session header: app version, build type, device, OS, detector model, work limit. The newest 10 sessions are kept; a session stops taking detailed entries at 8 MB and says so.
- **Detailed switch:** off in release builds, on in development builds, changed on Part B's page. It is kept on the headset only (not in the synced `prefs` document, so no contract change). Detailed adds one entry per detector result (count, top boxes with class, confidence and position, pass time) and one per lock step.
- **A mark:** `HudLog.Mark()` writes a numbered "mark" entry, so the owner can flag "it happened just now". In development builds it is bound to a controller chord until Part B adds a button.
- **Existing `Debug.Log` calls** (about 50) move to `HudLog` with an area and the same text. Core classes that take a log callback (`ProfileStore`, `ScanCatalogStore`, `LinkHub`, `ResourcePoll`) are given `HudLog` at their construction sites.

### 5.4 Getting logs off the headset — `apps/vr/tools/`

- `tools/logs.sh` pulls the headset's `logs/` folder with `adb` into `apps/vr/Logs/headset/` (git-ignored) and prints the newest file's path. `--watch` follows logcat for the app.
- `tools/log_summary.py <file>` shows a session in a screenful: duration; detector results per second and frame figures per work limit; locks made, mean time held, switches and losses **by reason**; label changes; marks with what happened in the two seconds before each; warnings and errors.

### 5.5 Use it on the lock

Owner session: a development build, a few minutes of scanning real objects, pressing the mark when the lock misbehaves. The log is pulled and summarised, and the evidence decides the change to `TargetLock` (thresholds, class handling, smoothing, or the detector's result rate). That fix is a separate small change, agreed after the numbers are in. The same session supplies the speed numbers the Highlight plan's owner check 1 still needs.

## 6. Part B — Logs page in the headset's settings

`Runtime/LogsSettingsPage.cs`, an `ISettingsPage` added to the list in `SettingsPanel.cs` (pattern: `ScanSettingsPage.cs`, `GeneralSettingsPage.cs`):

- **Detailed logging** toggle; **Mark** button; this session's file name, size, entry count, warnings and errors.
- The latest entries, 6 to a page, newest first, with a filter cycle (All / Warnings / Errors) and Older / Newer buttons. Read from `LogBuffer`, redrawn only when the page is open and the buffer has changed.
- **Clear old sessions** (two-press, like the panel's other destructive actions).
- Picture: `settings-logs.png` in the PlayMode shots, checked by eye.

## 7. Part C — live stream to the PC

Done after A and B. Its first step is the protocol text, before any code. Proposed shape:

- **Two new message types**, PC links only, added without a protocol version change (an unknown `type` is already ignored after the handshake):
  - `log.sub` (PC → headset): level (`off`, `info`, `warn`, `error`), `detail` on/off, and how much backlog to send first.
  - `log.lines` (headset → PC): a batch of entries in the same shape as the file's lines, at most every 500 ms, with caps on lines and bytes and a `dropped` count. An invalid one is dropped and the link stays open, as `sensors.*` are.
- **Three implementations, one contract:** `docs/companion/protocol.md` (section 9 and a new section 13), `packages/schema/hud-contract.json` (message types, limits) with `contract.ts` and its test, C# (`Core/Link`, `LinkService`), and Kotlin's contract check (the phone ignores both types).
- **Companion:** a log buffer in `packages/core/src/link/`; operations in `packages/core/src/ops/logs.ts` (`logs.status`, `logs.tail`, `logs.follow`, `logs.clear`) registered in `registry.ts`, so the desktop window, the `hud` commands and the MCP tools all get them from the one operation list; a Logs page in `apps/desktop/renderer`; the simulated headset in `packages/core/src/sim/` emits lines for tests.

## 8. Order of work

1. Bus and `LogFields`, with tests.
2. Logger core, service and file sink, with tests.
3. Lock reasons, with tests.
4. Publish sites, `HudReactions`, the `Debug.Log` move.
5. Pull script and summary. Then build, install, and the **owner session on the lock**.
6. Part B page and picture.
7. Part C: protocol text, schema and TypeScript, C#, Kotlin check, desktop page.
8. `apps/vr/CLAUDE.md` (events, `HudLog`, the privacy rule for log fields, `tools/logs.sh`), `PRD.md` (logging under privacy), quality review, then the push and pull-request questions.

Branch `feature/event-bus-logging`, from `feature/highlight-mode` (it needs the detector and speed readout there). About 10 to 12 commits.

## 9. Verification

- `apps/vr/tools/test.sh` — EditMode: bus (subscribe, dispose during publish, throwing handler), `LogFields` caps, `LogLine` round trip and escaping, `LogBuffer`, `LogRetention`, every `LockReason`, and a test that each event type's `Describe` yields only allowed field kinds.
- `apps/vr/tools/test.sh PlayMode` — the file sink writes and flushes a session file in a temp folder and survives pause; `ScanMode` with fakes publishes locked / switched / lost / completed in order; the three moved effect kicks still fire (existing pictures unchanged); `settings-logs.png`.
- `pnpm typecheck && pnpm test`, `pnpm test:phone-link`, `cd apps/android && ./gradlew test` for Part C.
- On the headset: `tools/logs.sh` returns a session file after a real session; `tools/log_summary.py` reports locks by reason; the speed line shows no change in frame time with lean logging, and the cost of detailed logging is read from the same line. None of this is claimed until it has been done on the headset.

## 10. Left to the builder

Ring and queue sizes within the caps above; the exact field names in each event; the mark chord; the summary script's layout; how `LogsSettingsPage` pages its rows.
