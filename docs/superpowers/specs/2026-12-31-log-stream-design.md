# Live log stream from the headset to the PC — design proposal

Status: **proposal, awaiting the owner's approval.** Nothing here is built. This is Part C of `2026-12-31-event-bus-logging-design.md` (section 7).

## 1. Why, goals, non-goals

The headset now keeps a session log: a file per session and a ring of the latest 500 entries. Reading it needs a USB cable (`apps/vr/tools/logs.sh`) or the headset's Logs page. During a test session the owner wants to read it on the PC while wearing the headset.

- **Goals:** see the headset's log on the PC within about a second; get the recent entries from before the link came up; say honestly when entries were lost; old and new builds keep working together.
- **Non-goals:** remote control of the headset (the PC cannot turn detailed logging on, press Mark or clear files); storage of logs by the phone; a change of protocol version; a guaranteed complete copy (the session file is that).

## 2. Proposed protocol text

Everything in this section is written to be pasted into `docs/companion/protocol.md`: two entries for section 9, a new section 13 (add it to the Contents line), one sentence in section 9 and one bullet in section 10.

### For section 9

**18. `log.sub`** (PC → headset). PC links only; see section 13.

```json
{ "type": "log.sub", "level": "info", "detail": false, "backlog": 500 }
```

**19. `log.lines`** (headset → PC). PC links only; see section 13.

```json
{ "type": "log.lines", "lines": [ { "t": 1798675200000, "l": "info", "a": "scan", "e": "scan.locked", "f": { "class": "cup", "confidence": 0.82 } }, { "t": 1798675200140, "l": "warn", "a": "link", "m": "Link: the sync state could not be saved." } ], "dropped": 0 }
```

Replace the last sentence of section 9 with: "The exception: an invalid sensor or log message is dropped and the link stays open (12.5, 13)."

### 13. Log messages

Two messages, valid only after `welcome` and only on a PC link (`challenge.kind` absent or `"pc"`). On a phone link they are ignored. They have no `seq` and no reply. They count as received traffic for the 45 s rule. The headset stores nothing for them beyond its own log files, and neither side forwards them to another device. An invalid one is **dropped whole, and the link stays open**, as for sensor messages. What went before stays in force. Unknown fields are ignored, and null is absent.

**`log.sub`** (PC → headset) says what the PC wants. It replaces the subscription before it.

| Field | Type and range | Meaning |
| --- | --- | --- |
| `level` | `"off"`, `"info"`, `"warn"`, `"error"` | The lowest level wanted. `"off"` stops the stream |
| `detail` | boolean | Whether detailed entries (`"d": true`) are wanted |
| `backlog` | integer, 0 to `logBacklogMaxLines` | How many earlier entries to send first |

A new connection starts with no subscription. A subscription ends with its link, so the PC sends `log.sub` again on every link. It sends it **only after it has received the headset's `sync.manifest`** on that link: an earlier one may be discarded while the headset is still opening the link.

`detail` filters only. It does not change what the headset records. Detailed entries exist only while the wearer's detailed switch is on.

**`log.lines`** (headset → PC) is sent only while the level is not `"off"`.

| Field | Type and range | Meaning |
| --- | --- | --- |
| `lines` | list of 0 to `logBatchMaxLines` line objects | Oldest first |
| `dropped` | integer, at least 0 | Entries lost since the previous `log.lines` of this subscription |

A **line** is exactly the object of one line of the session file:

| Field | Type and range | Meaning |
| --- | --- | --- |
| `t` | integer, at least 0 | Unix milliseconds on the **headset's** clock, not link time |
| `l` | `"info"`, `"warn"`, `"error"` | Level. Lower case, as in the file |
| `a` | text | Area, such as `scan` or `link` |
| `e` | *optional* text | Event name |
| `m` | *optional* text | Message |
| `f` | *optional* object; each value a number, boolean or text | The event's fields |
| `d` | *optional* boolean | `true` for a detailed entry |

- One line is at most `logLineMaxBytes` of UTF-8 as the headset writes it. A whole message is at most `logBatchMaxBytes`. The headset closes a batch before either batch limit is passed.
- The headset sends at most one `log.lines` every `logBatchIntervalMs`. It sends none when it has no line to send and nothing was dropped.
- **Filtering:** an entry is sent when its level is at least `level`, and it is not detailed or `detail` is true. Filtered entries are not counted as dropped. A `mark` entry is `info`.
- **Backlog:** the newest `backlog` entries that pass the filter, taken from the headset's ring of the latest 500, oldest first, over as many batches as needed. The live entries follow with no gap and no repeat within that subscription.
- **`dropped`:** the headset keeps a place in the ring, not a second queue. When the ring overwrites entries the headset has not yet read, it adds their number to `dropped`, whatever their level. So it is an upper bound on lost wanted entries. Entries older than the ring at the time of `log.sub` are not dropped entries. The count starts at 0 with each `log.sub`.
- **Reconnecting:** the subscription resets. A backlog after a reconnect may repeat lines the PC already holds. The PC removes those.
- **Privacy:** a log line must never hold a secret, key, pairing data, QR text, location, phone message body, note text, picture, request body or server address. Neither side writes the content of `log.lines` into a log of its own. The rule of 12.5 is unchanged: sensor content is never logged, so it cannot appear here; a log may name sensor groups, never their values.

### For section 10

- **The log stream is not encrypted**, like the rest of the traffic. Anyone who can read the network can read what the headset logs, including detector class names and the times of what the wearer did.

### Limits for `hud-contract.json` (in `protocol`)

| Name | Value | Why |
| --- | --- | --- |
| `logLevels` | `["off","info","warn","error"]` | The values of `log.sub.level` |
| `logBatchIntervalMs` | 500 | Feels live; two messages a second at most |
| `logBatchMaxLines` | 100 | 200 lines a second, well above lean logging |
| `logBatchMaxBytes` | 32768 | Holds about 15 full lines; small to parse in one frame; 64 KiB a second at most |
| `logBacklogMaxLines` | 500 | The whole ring (`LogBuffer.Capacity`) |
| `logLineMaxBytes` | 2048 | What `LogLine.MaxBytes` already enforces |

A full backlog of short lines takes 5 batches, about 2.5 s. At the worst line size it takes about 34 batches, about 17 s.

Both new types also go in `messageTypes`. `protocol.version` stays 1.

## 3. Are old peers safe?

Yes. The rule is at the end of section 9: "After the handshake an unknown `type` is ignored." I read the code of all three:

| Peer | Evidence | Result |
| --- | --- | --- |
| PC (TypeScript) | `packages/schema/src/link/messages.ts:259` calls an unlisted type ignorable; `packages/core/src/sync/incoming.ts:12-13` turns that into `ignore` | Ignores |
| Headset (C#) | `apps/vr/Assets/Hud/Core/Link/LinkMessages.cs:152-153` returns `UnknownType`; `LinkClient.cs:223` returns on it | Ignores |
| Phone (Kotlin) | `apps/android/link/.../wire/LinkCodec.kt:23` returns `Incoming.Ignored`; `server/LinkConnection.kt:179` does nothing with it | Ignores |
| Simulated headset | `packages/core/src/sim/session.ts:183` | Ignores |

Nothing closes the link today. Before `welcome` an unexpected type does end the link (section 4.1), and neither message is sent then.

**Three traps for the new builds.** Each would close a link if missed.

1. **Kotlin:** `ContractTest` requires the new types in `Contract.messageTypes`. They are then no longer unknown, and `ReadMessages.kt:35` throws for a type it cannot read, which gives `bad-message`. Add both to `neverRead` (`LinkCodec.kt:12`).
2. **TypeScript:** once `log.lines` is a listed type, an invalid one is `bad-message`. `isIgnorableMessage` must include types starting `log.`, as it does `sensors.`.
3. **C#:** an invalid `log.sub` must read as `UnknownType`, not `Bad`, as an invalid `sensors.sub` does.

One limit: a new PC cannot tell an old headset from a quiet one, because there is no reply. The PC shows "nothing received yet".

## 4. Changes by implementation

### Contract and protocol

- `docs/companion/protocol.md`: section 2 above.
- `packages/schema/hud-contract.json`: two message types, six entries.
- `packages/schema/src/contract.ts`: `MESSAGE_TYPES`, `LOG_LEVELS`. `tests/contract.test.ts`: assert `LOG_LEVELS`.
- `packages/schema/src/link/messages.ts` (or a new `log.ts`, as `sensors.ts`): the two schemas; extend `isIgnorableMessage`.
- `packages/schema/vectors/log.json`: valid and invalid cases, run by TypeScript and C#.

### PC (`packages/core`)

- `src/link/logBuffer.ts` (new): the latest 2000 lines and the dropped total, in memory only. It removes a line equal to one held from an earlier subscription. Cleared when the headset is forgotten.
- `src/link/hub.ts`: send `log.sub` after the headset's `sync.manifest`; put `log.lines` in the buffer. The sync session already ignores types it does not handle, and still restarts its silence timer. Drop a `log.lines` over `logBatchMaxBytes`. Never pass its content to the PC's logger.
- The default subscription is `info`, no detail, backlog 500. While followers run, it is the lowest level any asks for, with detail if any asks. A change on a live link sends `backlog: 0`. Each follower filters for itself.
- `src/ops/logs.ts` (new), registered in `registry.ts`, with a `LogControl` in `ops/context.ts` and a fake in `ops/testing.ts`:

| Op | Input → output | Mutates |
| --- | --- | --- |
| `logs.status` | none → connected, level, detail, lines held, dropped, time of the last line | no |
| `logs.tail` | `count` (1 to 500, default 100), `level` → lines from the buffer, dropped | no |
| `logs.follow` | `level`, `detail`, `seconds` (optional) → streams new lines; ends with received and dropped | no |
| `logs.clear` | none → lines removed | yes, not destructive: it empties the PC's buffer only, and the headset keeps its files |

`follow` is not `mutates` because shutdown waits much longer for a mutating operation (`service/local.ts`, `drain`).

The buffer lives in the process that holds the link. With no app and no `hud service` running there is nothing to read.

### CLI and MCP

`status`, `tail` and `clear` need nothing: both surfaces are generated from the operation list. `follow` is the first streaming operation that is not chat, and several places assume chat:

- `ops/context.ts` `OpEvent`: add `{ type: "logs.lines", lines, dropped }`; `service/protocol.ts` `opEvent` must list it, or it is refused on the socket.
- **Cancelling:** today an abort stops the caller's wait and the operation runs on (`service/local.ts`, `abortable`). Add `signal` to `OpContext`, set it in `local.ts`, and have `follow` end on it.
- `packages/cli/src/runOp.ts`: give `follow` an abort signal on Ctrl-C (only chat is handled now).
- `packages/cli/src/stream.ts`: print `logs.lines`, one line each; JSON lines with `--json`.
- `packages/cli/src/cli.ts`: add `--no-tools` to chat only, not to every streaming operation.
- `surfaceExceptions`: no `logs.follow` on `mcp`, no `logs.*` on `chat` (question 3). `mcp.ts` then needs no change.

### Desktop (`apps/desktop`)

`renderer/screens/logs/LogsScreen.tsx` and one line in `screens/registry.ts`. It shows `logs.status`, polls `logs.tail` once a second while open, filters by level, and has a Clear button. It does not use `logs.follow`: a streaming call from the page cannot be cancelled today (`electron/service/opCall.ts` passes no signal). So it shows no detailed entries.

### Simulator (`packages/core/src/sim`)

Handle `log.sub` in `session.ts`; let a test add entries, and send them as `log.lines` with the filter, limits and `dropped`. Keep the ring logic in a new `sim/log.ts`.

### Headset (C#)

- `Core/Link/`: `LogSubMessage` and `LogLinesMessage`; read the first, write the second. Lines are the strings of `LogLine.Format`, written into the array as they are, so file and wire cannot differ. I have not checked how `LinkWire` writes a raw value.
- `Core/Log/LogBuffer.cs`: one new method that reads the entries after a place, under one lock, and says how many were overwritten. `FromNewest` alone would race with Unity's log thread.
- `Core/Log/LogStreamer.cs` (new, no UnityEngine): subscription, place, filter, batch limits, `dropped`. EditMode tested.
- `Runtime/Link/`: the PC peer takes `log.sub`; `LinkReset` clears it. `LinkService.Tick` asks the streamer for a batch and sends it, on the main thread, reading `HudLogService.Recent`.
- Sending a batch must not itself write a log entry, or the stream feeds itself.
- `Tests/HudContractLinkTests.cs`: the new types and limits.

### Phone (Kotlin)

Contract only: `Contract.kt` gets the two types and six values (the test compares the whole `protocol` block), `ContractTest.kt` maps them, and `LinkCodec.neverRead` gets both types, with a test that each is ignored.

## 5. Before streaming: check the free-text lines

Events are private by construction (`LogFields` has no free text). Messages are not: `HudLog` messages and captured Unity lines go in as written, cut at 2 KB. One to check: `LinkConnection` logs `"ended, " + end.Detail`, and `Detail` can carry a socket's error text (`LinkEnd.FromClose`). I have not checked whether that text can name a server address. Review these call sites first, as task 0. The stream sends lines unencrypted, so a mistake would matter more than in a file.

## 6. Open questions

1. **Does the PC keep logs on disk?** Recommend no: memory only, 2000 lines. The headset's files remain the record.
2. **Stream whenever connected, or only when asked?** Recommend whenever connected, at `info` without detail, so that `logs.tail` has history when something has just gone wrong.
3. **Who may read log lines?** Recommend: desktop and CLI; `status`, `tail` and `clear` also on MCP, for debugging with Claude Code; `follow` not on MCP, as a tool call returns only at its end; nothing on the chat assistant. Note that MCP and chat send what they read to an AI provider, which goes past "nothing beyond the paired PC".
4. **May detailed entries be streamed?** Recommend yes, only through `hud logs follow --detail`, and only while the headset's own switch is on.
5. **Is the desktop page in this slice?** Recommend yes, last and as its own commit, so it can be left out without undoing anything.

## 7. Test plan and task order

**Tests**

- TypeScript: schemas and vectors; an invalid `log.lines` leaves the link open; buffer cap, duplicate removal and clear; each op; `follow` ends on abort and after `seconds`, and restores the default subscription; surface parity.
- TypeScript against the simulator: subscribe after manifest, backlog then live with no gap, level and detail filters, `dropped` after an overflow, resubscribe on reconnect, nothing on a phone link.
- C# EditMode: `LogStreamer` with a fake clock (interval, line and byte limits, filters, backlog, overflow), `LogBuffer`'s new read, message reading including invalid `log.sub`. PlayMode: a `log.sub` on a fake link gets lines.
- Kotlin: contract test; both types ignored. `pnpm test:phone-link` unchanged.
- On the headset (owner): lines appear in `hud logs follow`; reconnect brings the backlog once; the speed line shows no change in frame time with the stream on. None of this is claimed until done.

**Order**

0. Review the free-text log calls (section 5).
1. Protocol text, contract, schemas, vectors; the Kotlin contract change with it.
2. Simulator, buffer and hub.
3. Operations, `signal`, CLI printing, surface exceptions.
4. C#: buffer read, streamer, messages, `LinkService`.
5. Desktop page.
6. `apps/vr/CLAUDE.md` and `apps/desktop/CLAUDE.md` notes, then the owner's headset check.

The C# contract test fails from step 1 until step 4, so the two land together on the branch before any merge. Steps 2, 3 and 5 need no Unity or Gradle build.
