# Event Bus and Persistent Logging Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

## Context

The owner ran the YOLO11n build on the headset: Scan works, but the lock-on is unstable (jumps between objects, drops and re-locks, shakes or resizes, label changes). The app records nothing useful: about 50 `Debug.Log` lines go to logcat and are lost, and there is no record of locks, detector results or mode changes. App-wide happenings are spread over about 35 unrelated C# events. The owner asked for a persistent logging service and a comprehensive event hook system, and approved the design on 2026-12-31.

**Goal:** one typed in-app event bus; a session log on the headset that a script pulls; the scanner instrumented so the lock can be fixed from evidence; a Logs page in the headset's settings.

**Architecture:** `Hud.Core` gets `Core/Events/` (bus + event structs) and `Core/Log/` (entries, ring buffer, JSON lines, retention), all engine-free with EditMode tests. `Runtime/Log/HudLogService` subscribes to every event and to Unity's log, and writes JSON lines on a background thread. `TargetLock` reports why each lock changed. `Runtime/HudReactions` is the one place events drive effects.

**Tech stack:** Unity 6000.3.31f1, C# 9, NUnit EditMode + PlayMode, bash + Python 3 for the tools.

**Spec:** `docs/superpowers/specs/2026-12-31-event-bus-logging-design.md` (commit `cfcdbfb`).

**Scope of this plan:** Parts A and B of the spec. **Part C (live stream to the PC) gets its own plan** after B, because it changes the wire contract in three languages and starts with protocol text; Task 10 here writes that text only.

**Correction to the spec found while planning:** the kick in `ScanOverlay` (line 182) fires when the lock moves to a new object, not when a scan completes. Task 6 moves it as a *lock* reaction; Task 0 fixes the spec sentence.

## Global Constraints

- `apps/vr/CLAUDE.md` rules: logic in `Hud.Core` (`noEngineReferences: true`) with tests; files under about 300 to 400 lines; C# 9; wall-clock time (`HudTime`); a mode leaves nothing behind on `Exit`.
- **Privacy, enforced by shape:** events describe themselves only through `LogFields` (`Num`, `Flag`, `Id` ≤ 64 chars, `Name` ≤ 80 chars). The log never holds a secret, key, pairing data, QR text, location, phone message body, note text, picture, request body or server address. Moved `Debug.Log` messages keep their exact current text.
- **Cost:** lean logging allocates nothing per frame; file writes happen on a background thread; detailed entries are built only when `HudLog.Detailed` is true.
- **No behaviour change to the lock** in this plan. The fix comes after the owner's session.
- Existing class events stay. The bus is published next to them.
- Fixed values: ring buffer 500 entries; line cap 2 KB; 10 sessions kept; detailed entries stop at 8 MB per session; flush every 1 s and on pause and quit; speed summary every 5 s; folder `<persistentDataPath>/logs/`, file `session-YYYYMMDD-HHMMSS.jsonl`.
- One Unity process at a time; subagents run neither Unity, `pnpm install` nor Gradle. The lead runs `apps/vr/tools/test.sh` between tasks.
- Subagents on Sonnet or Haiku, `model` set on every call, never Fable.
- Commits: branch `feature/event-bus-logging`, subject `[real-world-object-highlighting-with-yolo] type(scope): summary`, descriptive body, files staged by name, never amend. `.claude/settings.json`, `reports/`, `research_notes/` stay untracked.

## Review Focus

1. **A subscriber throws during a publish** — other subscribers still run, the app keeps going, the fault is logged once per handler. (Task 1: `ThrowingHandler_DoesNotStopTheOthers`.)
2. **The app is paused or killed mid-session** — entries up to the last second are on disk, and the file is valid line by line. (Task 3: `Pause_FlushesEverythingQueued`; Task 2: `Parse_SkipsATruncatedLastLine`.)
3. **Log capture feeds itself** — our console sink's lines must not re-enter through Unity's log callback. (Task 3: `ConsoleSink_IsNotCapturedTwice`.)
4. **Storage is full or the folder is unwritable** — the app runs normally with the ring buffer only, and says so once. (Task 3: `UnwritableFolder_KeepsRunning`.)
5. **Something private reaches a log line** — an over-long or multi-line string is cut and flattened; no event can carry free text. (Task 1: `LogFields_CapAndFlatten`; Task 4: `EveryEvent_DescribesWithAllowedFieldsOnly`.)

---

## File Structure

Paths under `apps/vr/Assets/Hud/` unless they start with `apps/` or `docs/`.

| File | Responsibility |
| --- | --- |
| `Core/Events/HudEvents.cs` (new) | The bus, `IHudEvent`, `IHudEventSink` |
| `Core/Events/LogFields.cs` (new) | The capped field list an event fills |
| `Core/Events/AppEvents.cs`, `ModeEvents.cs`, `ScanEvents.cs`, `DetectorEvents.cs`, `LinkEvents.cs` (new) | Event structs by area |
| `Core/Log/LogEntry.cs`, `HudLog.cs`, `LogBuffer.cs`, `LogLine.cs`, `LogRetention.cs` (new) | Engine-free logging core |
| `Core/Scan/TargetLock.cs` (modify) | `LockStep Last` |
| `Runtime/Log/HudLogService.cs`, `FileLogSink.cs`, `ConsoleLogSink.cs` (new) | Service, background file writer, logcat |
| `Runtime/HudReactions.cs` (new) | Events → effects |
| `Runtime/HudApp.cs`, `Services/HudServices.cs`, `Modes/VisorModeHost.cs`, `AlertOverlay.cs`, `EditMode.cs`, `WidgetHost.cs`, `Scan/ScanMode.cs`, `Scan/ScanOverlay.cs`, `Scan/DetectorSpeedReadout.cs`, `Scan/QuestCameraFeed.cs`, `Link/LinkConnection.cs`, `Services/PhoneSensorService.cs`, `HudInput.cs`, `HudStorage.cs` (modify) | Publish sites and wiring |
| ~25 Runtime files with `Debug.Log*` (modify) | Move to `HudLog` |
| `Runtime/LogsSettingsPage.cs` (new), `Runtime/SettingsPanel.cs` (modify) | Part B |
| `apps/vr/tools/logs.sh`, `apps/vr/tools/log_summary.py` (new) | Pull and summarise |
| `Tests/HudEventsTests.cs`, `LogCoreTests.cs`, `EventCatalogueTests.cs`; `Tests/TargetLockTests.cs` (extend); `PlayTests/LogServiceTests.cs`, `EventPublishTests.cs`; `PlayTests/ScanModeTests.cs`, `SettingsTests.cs` (extend) | Tests |

Reused: `HudStorage` path pattern (`Runtime/HudStorage.cs`), `IHudService` and `HudServices.CreateAll` (`Runtime/Services/HudServices.cs`), `ISettingsPage` + `SettingsRows.Toggle/Cycle` (pattern: `Runtime/GeneralSettingsPage.cs`, two-press pattern in `ScanSettingsPage.cs`), `DetectorSpeed` and `DetectorSpeedReadout` (`Core/Scan/DetectorSpeed.cs`, `Runtime/Scan/DetectorSpeedReadout.cs`), `Detection.Iou` and `TargetPicker.Distance` (`Core/Scan/`), `FakeFeed`/`FakeDetector` (`PlayTests/ScanFakes.cs`), the `Shot(app, name)` helper pattern (`PlayTests/CatalogTests.cs`), `tools/test_summary.py` as the style for the Python tool.

---

## Task 0: Land the plan

- [ ] Copy this plan to `docs/superpowers/plans/2026-12-31-event-bus-logging.md`.
- [ ] In the spec §5.1, change "the scan-complete kick (`ScanOverlay`)" to "the new-lock kick (`ScanOverlay`)".
- [ ] `git check-ignore -v apps/vr/Logs/headset/x` → must be ignored; if not, add `apps/vr/Logs/` to `.gitignore` in this commit.
- [ ] Commit: `docs(vr): build plan for the event bus and logging`.

# Stage 1 — Core

## Task 1: Bus and fields

**Files:** Create `Core/Events/HudEvents.cs`, `Core/Events/LogFields.cs`, `Tests/HudEventsTests.cs`.

**Produces** (namespace `Hud.Core`):

```csharp
public enum LogFieldKind { Num, Flag, Id, Name }
public readonly struct LogField { public readonly string Key; public readonly LogFieldKind Kind;
  public readonly double Number; public readonly string Text; }   // Flag: Number 0/1
public sealed class LogFields {                    // reused; Clear() between events
  public const int MaxFields = 12, MaxId = 64, MaxName = 80;
  public LogFields Num(string key, double value);  // NaN/Infinity stored as 0
  public LogFields Flag(string key, bool value);
  public LogFields Id(string key, string value);   // cut to MaxId; control chars and newlines become spaces; null → ""
  public LogFields Name(string key, string value); // cut to MaxName; same cleaning
  public int Count { get; }  public LogField this[int i] { get; }  public void Clear();
}
public interface IHudEvent { string Name { get; }  void Describe(LogFields into); }
public interface IHudEventSink { void On<T>(in T e) where T : struct, IHudEvent; }
public sealed class HudEvents {
  public IDisposable Subscribe<T>(Action<T> handler) where T : struct, IHudEvent;
  public IDisposable SubscribeAll(IHudEventSink sink);
  public void Publish<T>(in T e) where T : struct, IHudEvent;
  public Action<string, Exception> Fault;          // (event name, exception); called once per faulty handler
}
```

- [ ] **Step 1: failing tests** `HudEventsTests`: `Subscribe_ReceivesOnlyItsType`; `Dispose_StopsDelivery`; `DisposeDuringPublish_IsSafe` (handler disposes itself and another; no throw; the other is not called again on the next publish); `SubscribeDuringPublish_TakesEffectNextPublish`; `ThrowingHandler_DoesNotStopTheOthers` (Review Focus 1: second handler runs, `Fault` called once across three publishes); `SubscribeAll_SeesEveryType`; `Publish_WithNoSubscribers_DoesNothing`; `LogFields_CapAndFlatten` (Review Focus 5: a 200-char string with `\n` → 64 chars for `Id`, 80 for `Name`, no newline); `LogFields_IgnoresFieldsPastTheMax`; `LogFields_NanBecomesZero`.
- [ ] **Step 2:** `apps/vr/tools/test.sh EditMode HudEvents` → FAIL (types missing).
- [ ] **Step 3:** implement. Per-type handler lists in a `Dictionary<Type, object>`; publish iterates a copy-on-write array so changes during a publish are safe without allocating on the steady path.
- [ ] **Step 4:** run → PASS.
- [ ] **Step 5:** Commit: `feat(vr): add the typed event bus`.

## Task 2: Logging core

**Files:** Create `Core/Log/LogEntry.cs`, `HudLog.cs`, `LogBuffer.cs`, `LogLine.cs`, `LogRetention.cs`, `Tests/LogCoreTests.cs`.

**Produces:**

```csharp
public enum LogLevel { Info, Warn, Error }
public sealed class LogEntry { public long Ms; public LogLevel Level; public string Area;   // "scan", "link", "app", "unity"…
  public string Event;      // event name or null
  public string Message;    // null for events
  public LogField[] Fields; // may be empty
  public bool Detailed; }
public interface ILogSink { void Write(LogEntry entry); }
public static class HudLog {
  public static bool Detailed;
  public static void Use(ILogSink sink, Func<long> clockMs);   // null sink = drop
  public static void Info(string area, string message);  public static void Warn(string area, string message);
  public static void Error(string area, string message); public static void Error(string area, Exception e); // type + message + first 8 stack lines
  public static void Event<T>(in T e, bool detailed = false) where T : struct, IHudEvent; // area = Name before the first '.'
  public static int Mark();                                    // writes event "mark" with Num("n"), returns n
}
public sealed class LogBuffer : ILogSink { public const int Capacity = 500;
  public int Count { get; } public int Version { get; }        // bumps on every write
  public int Warnings { get; } public int Errors { get; }
  public LogEntry FromNewest(int index); }
public static class LogLine { public const int MaxBytes = 2048;
  public static string Format(LogEntry e);                     // one line of JSON, no newline: {"t":..,"l":"info","a":"scan","e":"scan.locked","m":..,"f":{..},"d":true}
  public static bool TryParse(string line, out LogEntry e); }
public static class LogRetention { public const int KeepSessions = 10; public const long DetailedLimitBytes = 8L * 1024 * 1024;
  public static List<string> ToDelete(IReadOnlyList<string> sessionFileNames);  // names sort by time; newest KeepSessions kept; other names ignored
  public static string FileName(DateTime localStart); }        // "session-20261231-142805.jsonl"
```

- [ ] **Step 1: failing tests** `LogCoreTests`: `Format_RoundTrips` (all levels, an event with each field kind); `Format_EscapesQuotesBackslashesAndNewlines`; `Format_CutsToMaxBytes_AndStaysValidJson`; `Parse_SkipsATruncatedLastLine` (Review Focus 2: `TryParse` false, no throw); `Buffer_KeepsTheNewest500`; `Buffer_CountsWarningsAndErrors`; `Buffer_VersionBumpsPerWrite`; `Retention_DeletesAllButTheNewestTen`; `Retention_IgnoresOtherFiles`; `FileName_IsSortableByTime`; `HudLog_EventUsesTheNamePrefixAsArea`; `HudLog_DetailedEventIsDroppedWhenDetailedIsOff`; `HudLog_MarkCountsUp`; `HudLog_WithNoSink_DoesNothing`; `HudLog_ExceptionKeepsEightStackLines`.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement (hand-written JSON writer and a small reader for our own shape; no engine or Newtonsoft dependency in Core unless `Hud.Core.asmdef` already references it — check first and reuse if it does). **Step 4:** run → PASS.
- [ ] **Step 5:** Commit: `feat(vr): add the logging core`.

## Task 3: Log service and sinks

**Files:** Create `Runtime/Log/HudLogService.cs`, `FileLogSink.cs`, `ConsoleLogSink.cs`, `PlayTests/LogServiceTests.cs`. Modify `Runtime/HudStorage.cs` (`LogsDir`), `Runtime/Services/HudServices.cs`, `Runtime/HudApp.cs`.

**Consumes:** Tasks 1 and 2. **Produces:**

```csharp
// HudStorage
public static string LogsDir { get; }               // Path.Combine(Application.persistentDataPath, "logs")
// HudApp
public HudEvents Events { get; private set; }       // created first in Awake
public sealed class HudLogService : IHudService, IHudEventSink, IDisposable {
  public HudLogService(HudApp app, string folder = null);    // null = HudStorage.LogsDir
  public LogBuffer Recent { get; }
  public string SessionFile { get; }   public long SessionBytes { get; }   public bool FileProblem { get; }
  public bool Detailed { get; set; }                // PlayerPrefs "hud.log.detailed"; default Debug.isDebugBuild
  public void Flush();                              // blocks until the queue is on disk
  public int ClearOldSessions();                    // deletes all but this session's file; returns how many
}
```

- [ ] **Step 1: failing PlayMode tests** `LogServiceTests` (temp folder, removed in teardown): `Session_StartsWithAHeaderLine` (event `app.started` with `Name("version")`, `Flag("dev")`, `Name("device")`, `Name("os")`, `Name("model")`, `Num("layers")`, `Num("ms")`); `Event_LandsInTheFileAndTheBuffer`; `Pause_FlushesEverythingQueued` (Review Focus 2: 200 entries, `OnApplicationPause(true)` path, file has 201 parseable lines); `UnityLogError_IsCaptured` (area `unity`); `ConsoleSink_IsNotCapturedTwice` (Review Focus 3: one `HudLog.Warn` → exactly one file line); `UnwritableFolder_KeepsRunning` (Review Focus 4: folder path is an existing file; `FileProblem` true, buffer still fills, one warning); `OldSessions_ArePrunedAtStart` (12 fake files → 10 + the new one's rule per `LogRetention`); `DetailedLimit_StopsDetailedEntriesOnly`; `Dispose_ClosesTheFile`.
- [ ] **Step 2:** run → FAIL.
- [ ] **Step 3:** implement. `FileLogSink`: a `ConcurrentQueue<string>` + one background thread with an `AutoResetEvent`, woken each second and on `Flush`; UTF-8, append, `FileShare.Read`. `ConsoleLogSink`: `Debug.unityLogger.Log` with a `[HUD] ` prefix inside a thread-static "writing" guard that the `logMessageReceivedThreaded` handler checks; the handler also drops lines starting with `[HUD] `. `HudLogService` registers `HudLog.Use`, `app.Events.SubscribeAll(this)`, `app.Events.Fault`, `app.PauseChanged` (flush on pause), flushes in `Dispose`, and is the **first** `Add` in `HudServices.CreateAll`.
- [ ] **Step 4:** `apps/vr/tools/test.sh` and `PlayMode` → all pass.
- [ ] **Step 5:** Commit: `feat(vr): write a session log on the headset`.

# Stage 2 — Events through the app

## Task 4: Event catalogue

**Files:** Create `Core/Events/AppEvents.cs`, `ModeEvents.cs`, `ScanEvents.cs`, `DetectorEvents.cs`, `LinkEvents.cs`, `Tests/EventCatalogueTests.cs`.

**Produces** (all `readonly struct … : IHudEvent`; fields public; names fixed):

| Struct | `Name` | Fields |
| --- | --- | --- |
| `AppStarted` | `app.started` | as Task 3's header |
| `AppPaused` | `app.paused` | `Flag paused` |
| `AppRebuilt` | `app.rebuilt` | `Id profile`, `Id theme`, `Flag animated`, `Flag themeChanged` |
| `ProfileChanged` | `app.profile` | `Id profile` |
| `SaveFailed` | `app.save-failed` | `Name what` ("state" / "profile") |
| `ButtonPressed` | `input.button` | `Name button` |
| `EditModeChanged` | `edit.changed` | `Flag on` |
| `AlertRaised` / `AlertAcknowledged` | `alert.raised` / `alert.acknowledged` | `Flag urgent` (no text) |
| `WidgetFailed` | `widget.failed` | `Id widget` |
| `ModeChanged` | `mode.changed` | `Id from`, `Id to` |
| `ModeSuspended` | `mode.suspended` | `Id mode`, `Flag suspended`, `Flag edit`, `Flag alert` |
| `ModeFailed` | `mode.failed` | `Id mode`, `Name error` (exception type name only) |
| `ScanLockChanged` | `scan.lock` | `Name change`, `Name reason`, `Num lockId`, `Name label`, `Num confidence`, `Num iou`, `Num boxes`, `Num sameClass`, `Num moved`, `Num resized`, `Num heldMs` |
| `ScanPhaseChanged` | `scan.phase` | `Name from`, `Name to`, `Num lockId` |
| `ScanCompleted` | `scan.completed` | `Name label`, `Num confidence`, `Num distance` (−1 unknown) |
| `ScanSaved` | `scan.saved` | `Flag ok` |
| `DetectorResult` (detailed) | `detector.result` | `Num id`, `Num boxes`, `Num passMs`, top 2 boxes as `Name l0`, `Num c0`, `Num x0`, `Num y0` (+`1`) |
| `DetectorSpeedSummary` | `detector.speed` | `Num perSecond`, `Num frameMs`, `Num worstMs`, `Num longFrames`, `Num layers`, `Num ms` |
| `DetectorBudgetChanged` | `detector.budget` | `Num layers`, `Num ms` |
| `DetectorProblem` | `detector.problem` | `Name problem` |
| `CameraChanged` | `camera.changed` | `Name state` ("opened", "restarted", "problem", "denied"), `Num width`, `Num height` |
| `LinkChanged` | `link.changed` | `Name peer` ("pc" / "phone"), `Flag up` |
| `LinkSynced` | `link.synced` | `Name peer`, `Num count` |
| `LinkPaired` | `link.paired` | `Name peer`, `Flag paired` |
| `PhoneFeedChanged` | `phone.feed` | `Name group`, `Flag fresh` |

- [ ] **Step 1: failing test** `EventCatalogueTests.EveryEvent_DescribesWithAllowedFieldsOnly` (Review Focus 5): reflect over every `IHudEvent` struct in `Hud.Core`, `Describe` a default instance, assert `Name` matches `^[a-z]+\.[a-z-]+$`, names are unique, field count ≤ `MaxFields`, and no public field of the struct is a `string` other than those passed through `Id`/`Name` (assert by listing string fields against an allow-list in the test). Plus `ScanLockChanged_RoundTripsThroughALogLine`.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement the structs. **Step 4:** run → PASS.
- [ ] **Step 5:** Commit: `feat(vr): define the HUD's events`.

## Task 5: Why a lock changed

**Files:** Modify `Core/Scan/TargetLock.cs`, `Tests/TargetLockTests.cs`.

**Produces:**

```csharp
public enum LockChange { None, Kept, Acquired, Switched, Lost }
public enum LockReason { None, NoBoxNearAim, OverlapTooLow, ClassChanged, GraceExpired, Cleared }
public struct LockStep { public LockChange Change; public LockReason Reason; public float BestIou;   // best overlap of any box with the old target
  public int SameClassBoxes, Boxes; public float MovedBy, ResizedBy; public long HeldMs; }
public LockStep Last { get; private set; }   // set by Update and Clear
```

Meanings: `Kept` = `FindSame` matched (`MovedBy` = centre distance raw-vs-smoothed, `ResizedBy` = |raw area − smoothed area| / smoothed area). `Acquired` = picked with no target before. `Switched` = picked while a target was held; `Reason` = `ClassChanged` when the best-overlapping box (IoU ≥ `SameObjectIou`) has another class, `OverlapTooLow` when a same-class box exists near the aim but below `SameObjectIou`, else `NoBoxNearAim` (the old object left the aim and another was picked). `None` + `NoBoxNearAim` = holding through the grace period. `Lost` + `GraceExpired` / `Cleared`. `HeldMs` = time since the current lock id began.

- [ ] **Step 1: failing tests** added to `TargetLockTests`: one per row above (`Last_Kept_ReportsMoveAndResize`, `Last_Acquired`, `Last_Switched_ClassChanged`, `Last_Switched_OverlapTooLow`, `Last_Switched_NoBoxNearAim`, `Last_Holding_DuringGrace`, `Last_Lost_GraceExpired`, `Last_Lost_Cleared`, `Last_HeldMs_CountsFromTheLock`), plus `ExistingBehaviour_IsUnchanged`: replay a fixed 30-result sequence and assert the same `HasTarget` / `LockId` / `Target` as recorded from today's code (record the expected values by running the sequence before the change).
- [ ] **Step 2:** run → FAIL. **Step 3:** implement without touching the decisions. **Step 4:** run → PASS, including every existing `TargetLockTests` case.
- [ ] **Step 5:** Commit: `feat(vr): have the target lock say why it changed`.

## Task 6: Publish sites and reactions

**Files:** Create `Runtime/HudReactions.cs`, `PlayTests/EventPublishTests.cs`. Modify `HudApp.cs`, `Modes/VisorModeHost.cs`, `AlertOverlay.cs`, `EditMode.cs`, `WidgetHost.cs`, `HudInput.cs`, `Scan/ScanMode.cs`, `Scan/ScanOverlay.cs`, `Scan/DetectorSpeedReadout.cs`, `Scan/QuestCameraFeed.cs`, `Link/LinkConnection.cs`, `Services/PhoneSensorService.cs`; extend `PlayTests/ScanModeTests.cs`.

**Produces:** `public sealed class HudReactions : IDisposable { public HudReactions(HudApp app); }` — created in `HudApp.Awake` after `Alerts`, disposed in `OnDestroy`. It subscribes: `AppRebuilt` with `Animated && ThemeChanged` → `VisorEffects.Kick(0.6f)`; `AlertRaised` → `Kick(1f)`; `ScanLockChanged` with `Acquired` or `Switched` → `Kick(0.5f)`. The three direct `Kick` calls are removed from `HudApp.Rebuild`, `AlertOverlay.Begin` and `ScanOverlay` (its `settleStart` line stays). `EntranceMotion`'s kick stays.

Publish map: `HudApp` → `AppRebuilt`, `ProfileChanged`, `AppPaused`, `SaveFailed`; `HudInput` → `ButtonPressed` (one helper at the point each existing event is raised); `VisorModeHost.Set` → `ModeChanged`, `ApplySuspension` → `ModeSuspended`, `Fail` → `ModeFailed`; `AlertOverlay.Begin` / `Acknowledge` → alert events; `EditMode.Enter` / `Exit` → `EditModeChanged`; `WidgetHost` (line ~166) → `WidgetFailed`; `ScanMode.Scan` → after `targets.Update`, `ScanLockChanged` when `Last.Change` is not `None`/`Kept` always, and for `Kept`/`None` only as a detailed event; `ScanPhaseChanged` when `session.Phase` differs from last tick; `ScanCompleted`, `ScanSaved`; `DetectorResult` (detailed) on a new `ResultId`; `DetectorProblem` when `detector.Problem` first becomes non-null; `DetectorSpeedReadout` → `DetectorBudgetChanged` in `StepBudget`, `DetectorSpeedSummary` every 5 s (in every build, so the readout's `Tick` keeps counting when not a debug build but draws nothing); `QuestCameraFeed` → `CameraChanged`; `LinkConnection` `Up`/`Down`/pairing → link events with `peer` from its `PeerKind`; `PhoneSensorService` → `PhoneFeedChanged` on stale/fresh transitions.

- [ ] **Step 1: failing PlayMode tests.** `EventPublishTests`: `ModeSwitch_PublishesModeChanged`; `Alert_PublishesRaisedThenAcknowledged_AndStillKicks` (`VisorEffects.Kicked` fires with 1f); `ThemeSwitch_StillKicks` (0.6f); `EditMode_PublishesOnAndOff`; `Rebuild_PublishesAppRebuilt`. In `ScanModeTests`: `Lock_PublishesAcquiredThenSwitchedThenLost_InOrder` (with `FakeDetector` boxes; reasons asserted); `NewLock_StillKicks` (0.5f, once per lock id); `HoldToScan_PublishesPhasesAndCompleted`; `DetailedOff_PublishesNoDetectorResult`.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement. **Step 4:** `test.sh` + `PlayMode` → all pass; existing pictures in `Logs/shots` unchanged by eye (`scan-lock.png`, an alert shot).
- [ ] **Step 5:** Commit: `feat(vr): publish the HUD's events and drive effects from them`.

## Task 7: Move `Debug.Log` to `HudLog`

**Files:** the ~25 Runtime files listed by `grep -rn "Debug\.Log" apps/vr/Assets/Hud/Runtime` (Haiku worker; mechanical).

- [ ] **Step 1:** Replace each call: `Debug.LogWarning("[HUD] X")` → `HudLog.Warn("<area>", "X")` (prefix dropped; the console sink adds it), `Debug.Log` → `Info`, `Debug.LogError` → `Error`, `Debug.LogException(e)` → `HudLog.Error("<area>", e)`. Areas by folder: `app`, `storage`, `widgets`, `scan`, `camera`, `link`, `phone`, `weather`, `visor`, `ui`, `monitor`, `controllers`. **Message text unchanged.** Log callbacks handed to Core (`ProfileStore`, `ScanCatalogStore`, `LinkHub`, `ResourcePoll`, `LinkConnection.Log`) become lambdas onto `HudLog`. `Editor/` files keep `Debug.Log`.
- [ ] **Step 2:** `grep -rn "Debug\.Log" apps/vr/Assets/Hud/Runtime` → only `Runtime/Log/ConsoleLogSink.cs`.
- [ ] **Step 3:** `test.sh` + `PlayMode` → all pass (tests that use `LogAssert.Expect` still see the same text with the `[HUD] ` prefix; fix any that matched an unprefixed camera line by keeping that line's text identical through the sink).
- [ ] **Step 4:** Commit: `refactor(vr): send the app's log lines through HudLog`.

# Stage 3 — Off the headset, and the owner's session

## Task 8: Pull script, summary, mark button

**Files:** Create `apps/vr/tools/logs.sh`, `apps/vr/tools/log_summary.py`. Modify `Runtime/HudInput.cs` (`DevMarkPressed`: dev builds only, `<XRController>{LeftHand}/{SecondaryButton}` held with `{RightHand}/{PrimaryButton}` is too fiddly — use `<XRController>{LeftHand}/thumbstickClicked`, `<Keyboard>/m`; confirm it is unbound first and say so in the commit body if another button is used), `Runtime/Log/HudLogService.cs` (subscribe: `HudLog.Mark()` then `app.Alerts.Notify("Mark " + n)`).

- [ ] **Step 1:** `logs.sh`: `adb shell run-as`-free pull — `adb pull /sdcard/Android/data/com.areimel.quest3hud/files/logs apps/vr/Logs/headset/` (the persistent data folder); prints the newest file. `--watch` runs `adb logcat -s Unity`. `--summary` runs the summary on the newest file. Exits non-zero with a plain message when no device is listed.
- [ ] **Step 2:** `log_summary.py <file>` (stdlib only, run with `python3 -I`): header line; duration; per work limit: results/s, frame ms, worst, long frames (from `detector.speed`); locks: count, mean and median held ms, switches and losses **by reason**, label changes per minute; `Kept` jitter (mean and p95 `moved`, `resized`) when detailed entries exist; each mark with the events in the 2 s before it; warnings and errors by area. Skips unparseable lines and counts them.
- [ ] **Step 3:** Test the summary off-headset: a PlayMode run writes a session file under `Logs/`; run the script on it and on a hand-truncated copy → exit 0, sensible output.
- [ ] **Step 4:** Commit: `feat(vr): pull and summarise headset logs`.

### Owner session (gate)

- [ ] Ask before building and deploying (development build). Checklist for the owner: unplugged, two minutes of warm-up; in Scan mode aim at 5 or 6 different objects for about 20 s each, press the mark whenever the lock misbehaves; step the work limit (left X) once through all three; then plug in and say so.
- [ ] Lead: `tools/logs.sh --summary`; confirm on the headset that lean logging shows no change on the speed line and read the cost of detailed logging from it; bring the owner the lock evidence and the proposed `TargetLock` change, plus the speed numbers for the Highlight plan's owner check 1. **The fix is agreed with the owner, then made as its own commit with tests.**

# Stage 4 — Logs page, hand-over

## Task 9: Logs page in settings

**Files:** Create `Runtime/LogsSettingsPage.cs`. Modify `Runtime/SettingsPanel.cs` (add after `ScanSettingsPage`), `PlayTests/SettingsTests.cs`.

**Produces:** `public sealed class LogsSettingsPage : ISettingsPage { public LogsSettingsPage(HudApp app, Action refresh); }`, title "Logs". Rows: `Toggle("Detailed logging")`; a line "Session" with file name, size and counts (`n entries, w warnings, e errors`); `Cycle("Show", All / Warnings / Errors)`; 6 entry lines newest first (`HH:mm:ss  area  text`, text = message or event name + up to 3 fields, cut to the row width); a button line `Older` / `Newer` / `Mark`; `Clear old sessions` (two-press, pattern from `ScanSettingsPage`; `Disarm` cancels). The panel refreshes the page when `Recent.Version` changed, at most twice a second, only while this page is open.

- [ ] **Step 1: failing PlayMode tests** in `SettingsTests`: `LogsPage_ShowsTheNewestEntries`; `LogsPage_FilterShowsOnlyErrors`; `LogsPage_DetailedToggleSticks`; `LogsPage_ClearNeedsTwoPresses`; picture `settings-logs.png`.
- [ ] **Step 2:** run → FAIL. **Step 3:** implement. **Step 4:** pass; look at the picture (readable, nothing clipped, panel width unchanged on other pages).
- [ ] **Step 5:** Commit: `feat(vr): add a Logs page to the headset's settings`.

## Task 10: Documents, Part C protocol text, review

- [ ] `apps/vr/CLAUDE.md`: `app.Events` and when to publish versus a class event; `HudLog` replaces `Debug.Log` in Runtime; the `LogFields` privacy rule; `tools/logs.sh`; `HudReactions` as the home of event-driven effects; also fix the stale detector notes (YOLO11n, Vulkan scene tests). `PRD.md` §7.4: what the log holds and never holds, and where it lives. Commit: `docs(vr): record the event bus and logging`.
- [ ] Draft the Part C protocol text (`log.sub`, `log.lines`, limits) as a proposal in `docs/superpowers/specs/2026-12-31-log-stream-design.md` — **not** in `protocol.md` yet. Commit, and ask the owner to approve it; Part C's own plan follows.
- [ ] Three `feature-dev:code-reviewer` subagents in parallel (Sonnet): simplicity / DRY; bugs / threading / file handling; project conventions and the privacy rule. Present findings to the owner; fix what they choose.
- [ ] Wrap-up per commit-checkpoints: `git log --oneline 257bdbc..HEAD`, then the push and pull-request questions.

---

## Verification

- `apps/vr/tools/test.sh` — EditMode: `HudEventsTests`, `LogCoreTests`, `EventCatalogueTests`, `TargetLockTests` (old and new cases).
- `apps/vr/tools/test.sh PlayMode` — `LogServiceTests`, `EventPublishTests`, `ScanModeTests`, `SettingsTests`; look at `Logs/shots/settings-logs.png` and `scan-lock.png`.
- `pnpm typecheck && pnpm test` — unchanged code, run once before the last commit as the repo's gate.
- Off-headset end to end: a PlayMode run produces a session file; `tools/log_summary.py` reads it.
- Headset: the owner session. Whether the file is pullable from the persistent data folder, frame cost, and the lock evidence are only known there; nothing about them is claimed before.

## Execution

Subagent-driven. Stage 1: Tasks 1 and 2 in parallel (Sonnet, separate folders), then Task 3. Stage 2: Tasks 4 and 5 in parallel (Sonnet), then Task 6 (Sonnet), then Task 7 (Haiku). Task 8 by the lead with a Haiku worker for the Python script. Task 9 Sonnet. A fresh reviewer per task before the next starts. The lead runs every Unity run, build and deploy, and commits.
