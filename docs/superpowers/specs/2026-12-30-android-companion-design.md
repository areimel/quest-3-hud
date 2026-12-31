# Android companion app, first version: design

## Context

The Quest 3 HUD has no GPS, no reliable compass, no step data and no mobile data (`PRD.md` §4). The owner wants an Android app in `apps/android` that pairs with the headset the way the PC companion does, offers basic HUD config, and above all lends the headset what the phone has: sensors, mobile data and later its camera.

This document covers the **first version**: pairing, a live sensor feed, HUD readouts for it, and basic config. It is built on branch `feature/android-companion`. Neither the headset link nor this app has run on real hardware yet; this version is proven with tests and a simulated headset, then handed to the owner with a checklist.

What exploration found, which shapes the design:

- The headset is the client of the link and the PC is the server. A phone on its own hotspot shares a local network with the headset, so the phone can take the server role with no change to the local-only rule.
- The headset's link code assumes one peer: one `pairing.json`, one stored clock offset, one `LinkSync`. Two `LinkSync` objects sharing today's `LinkEdits` would lose edits, because `Take` hands each edit out once, and an edit that arrives from one peer is never forwarded to another.
- A phone compass reports where the phone points, not where the head points. It can set and correct the headset's north; it cannot replace head yaw.
- The weather place is a synced document. Writing GPS fixes into it would create an edit, a sync and a forecast refetch on every fix.
- The protocol asks for a QR code 12 cm wide. A phone cannot show that. Holding the phone closer should compensate; this is untested, and the typed code remains.
- Mobile data needs no code: the phone's hotspot gives the headset internet.

## Decisions (owner's answers)

| Topic | Decision |
| --- | --- |
| Where it is used | Outdoors on foot; at home away from the PC; travelling; at the desk beside the PC |
| First version | Pairing, sensor feed (GPS, north, steps, phone battery and signal), HUD readouts, basic config |
| Phone's role | Alongside the PC: the headset holds two links, each optional |
| App technology | Native Kotlin with Jetpack Compose |
| Link design | The phone is a second PC-style peer; sensor readings are live messages on the same connection |
| HUD readouts | Separate widgets: Location, Motion, Phone. The heading strip gains real north; weather gains automatic location |
| Sync scope | Config only: profiles, notes, timer, weather place, preferences. Scans and pictures stay between headset and PC |
| Done means | Tests in all three languages, the simulated headset syncing with the phone's server code on the PC, a debug APK that builds, and an on-phone checklist |

## Goals, non-goals, anti-goals

**Goals.** The owner can pair a phone, see phone readings on the HUD within a second or two, have north and weather follow the phone, and change the active profile, preferences, notes, the timer and the weather place from the phone, with or without the PC also paired.

**Non-goals (later projects, in rough order).** Camera video on a floating panel; notifications, calls and messages; media controls; calendar; the phone as keyboard, trackpad or dictation mic; alarms that sound on the phone while the headset sleeps; Scan descriptions through the phone; waypoints and a breadcrumb trail; encrypted traffic; a visual profile layout editor on the phone; changes to shipped profiles; Play Store release.

**Anti-goals.** Location, secrets or request bodies in any log. A phone pairing that takes the Scan describer away from the PC. PC and phone silently holding different content. Sensors that keep running, and draining the phone, when nothing on the HUD shows them.

## Approaches considered

| Question | Chosen | Others, and why not |
| --- | --- | --- |
| How the phone connects | Second PC-style peer, sensors on the same connection | A separate sensor channel now: streaming plumbing before anything needs it. Sensors as a synced document: every reading becomes an edit that is stored and forwarded |
| Phone beside the PC | Two links at once | Phone instead of the PC: re-pair on every switch. Sensors only: config edits work only while connected |
| App technology | Kotlin + Compose | React Native: background sensors and video need native modules anyway, and `packages/core`'s Node server does not run on a phone |
| HUD readouts | Three widgets | One widget with selectable readings: less layout freedom. Existing widgets only: no speed, altitude or steps |
| Phone's stored copy | Config kinds | Everything: adds picture transfer and storage. Nothing: not an equal peer |

## Protocol changes

The contract stays `docs/companion/protocol.md`, **version 1**. Every change is an optional field or a new message type, so a PC and a headset built before this change keep working with each other. Before a phone is paired, the headset and the PC app must both be updated, because an older PC does not accept a `ph_` revision; all three are built from this repo, so there is no capability signal. "Server" below means the PC or the phone.

1. **Peer kind.** A phone's device id is `ph_` and 16 hex digits. `deviceIdPattern` becomes `^(hs|pc|ph)_[0-9a-f]{16}$`. `challenge` gains optional `kind`: `"pc"` (default when absent) or `"phone"`. The QR payload gains optional `k=phone`; with it, `i` must be a `ph_` id, without it a `pc_` id. Field names `pcId`, `pcName`, `pcMs` stay and mean the server's. A revision's `d` may be any of the three prefixes; ties still break by ordinal comparison of `d`.
2. **Served kinds.** `welcome` gains optional `docKinds`, a list of document kinds the server holds. Absent means all. The phone sends `["profile","notes","timer","weather","prefs"]`. For that link the headset leaves every other kind out of its manifest and never sends one; a server rejects a kind it does not serve with `unknown-kind`. A server that does not serve `scan` never sends `pictures.want` and is never asked for a picture.
3. **One link time.** Link time is the clock of the **authority**: the PC whenever a PC is paired (connected or not), otherwise the phone. The headset keeps one stored offset, and only the authority link's measurements change it. `ping` gains optional `linkMs`, the headset's current link time. A phone that receives `linkMs` keeps `linkOffsetMs = linkMs − own clock` (updated like the headset's offset: after the first sample, then only when it moves more than the deadband) and uses `own clock + linkOffsetMs` for revisions, the future-skew check and timer times. With no `linkMs`, or before the first one, its offset is 0. Timer times on the wire are always in link time.
4. **Forwarding.** When the headset applies a document from one server, it sends the same document, **with its revision unchanged**, to the other server if that one is connected and serves the kind. A server offline at the time catches up through its next manifest, as today. Servers never talk to each other.
5. **Timer.** "While connected, only the headset writes automatic changes" holds for the phone as for the PC.
6. **Sensors.** Three new messages, valid only after the handshake, only on a link whose server said `kind: "phone"`:
   - `sensors.sub`, headset to phone: `{ "type": "sensors.sub", "groups": ["location","heading","steps","battery","signal"], "locationRate": "live" }`. It replaces the earlier subscription; an empty list stops the feed. The phone runs only the sensors for wanted groups (steps excepted, below). Optional `locationRate` is `"live"` (default, a fix about every second) or `"slow"` (low power, a fix about every 5 minutes by time, enough for weather). A new connection starts with no subscription.
   - `sensors.data`, phone to headset, at most once a second and only when subscribed: `{ "type": "sensors.data", "v": 1, "atMs": <phone clock>, ...groups }`. Every group and every field in a group is optional; a missing value means unknown. It is never acked, stored, forwarded or logged. The headset treats a group as unknown when no value has arrived for `sensorStaleAfterMs`.

   | Group | Fields |
   | --- | --- |
   | `location` | `lat`, `lon` (degrees), `accuracyM`, `altitudeM`, `speedMps`, `courseDeg` (0 to 360, direction of travel), `fixMs` |
   | `heading` | `magneticDeg`, `trueDeg` (0 to 360, where the top edge of the phone points), `accuracy` (`"low"`, `"medium"`, `"high"`) |
   | `steps` | `today` (steps counted today while sharing was on), `sinceMs` (when today's count began) |
   | `battery` | `percent` (0 to 100), `charging` |
   | `signal` | `network` (`"none"`, `"wifi"`, `"cell"`), `generation` (`"2g"`…`"5g"`, cell only), `bars` (0 to 4) |

   - `sensors.align`, phone to headset: `{ "type": "sensors.align", "atMs": <phone clock> }`, sent when the owner presses Align in the phone app. No reply. The headset applies it only if it holds a fresh `heading` and "Use phone north" is on, and says which in a notice.

   Numbers out of range, or a `v` the headset does not know, make the headset drop the message, not the link.

   **Steps are the one exception to "only while subscribed".** Android's step counter counts only while registered and reports a total since boot, so while sharing is on and the Steps switch is on the phone keeps it registered (it is a low-power sensor) and stores a baseline at local midnight.
7. **Pairing a phone.** Offers, proofs, the typed code and `unpair` are unchanged. The QR drawing rule is relaxed for a phone: as large as the screen allows, with a note in the app to hold it about 25 cm from the headset.

`packages/schema/hud-contract.json` carries the new values (`deviceIdPattern`, `peerKinds`, `messageTypes`, `phoneDocumentKinds`, `sensorGroups`, `sensorIntervalMs`, `sensorStaleAfterMs`, enum values, the three widgets, `phoneOps`). `packages/schema/vectors/` gains cases for phone pairing URIs, `ph_` ids and revisions, and valid and invalid sensor messages, in a new `sensors.json` and in the existing files. TypeScript, C# and Kotlin all run them.

## Headset

**Link, two peers** (`apps/vr/Assets/Hud/Core/Link`, `Runtime/Link`):

- `PeerKind` (Pc, Phone) and its id prefix live in one place; `PairingRecord`, `PairingPayload`, `LinkMessages`, `SyncIndex` and `LinkProof` accept the phone's.
- One pairing record per kind: `pairing.json` stays the PC's, `pairing-phone.json` is the phone's. Pairing a phone never replaces the PC and the reverse.
- One shared `SyncIndex` and `LinkEdits`. One `LinkSync`, `LinkConnection` and outbox per peer. A coordinator owns the gather timer and the single `Take`, adds the ids to every connected peer's outbox (filtered by that peer's kinds), and queues documents applied from one peer, plus send-backs and repaired revisions, on the other.
- Only the authority link sets the stored offset.
- **Finding the phone on another network.** The phone's address differs between home Wi-Fi and its own hotspot. For the phone pairing the headset keeps a history of up to 8 addresses that worked, merges `welcome`'s addresses into it, and after those fail tries the Wi-Fi default gateway (on a hotspot, the phone). The handshake proves it is the paired phone. Only when all fail is the wearer asked to pair again.
- Pictures, the picture queue and the Scan describer stay with the PC link only.
- `LinkService` keeps its public shape for the PC; the phone link is wired in new files so no file passes the size limit.

**Phone feed** (`Core/Phone`, plain C#, tested; mirrors `Core/Monitor`):

- `PhoneSnapshot`: the typed latest readings, each nullable. `PhoneMonitor`: takes parsed `sensors.data`, applies staleness per group.
- `NorthCorrection`: the headset's north is `head yaw − phone bearing` at the moment of a correction. Two sources: an explicit **Align** (the wearer points the phone where they are looking and presses the button on the heading strip or the phone app; uses `trueDeg`, or `magneticDeg` if that is all there is), and **course while walking** (when `speedMps` is above about 1 m/s with good accuracy, the course nudges north slowly, with angle wrapping, on the assumption that the wearer mostly faces where they walk). The manual "Set north" still works and wins until the next Align.
- `PhonePlace`: the effective weather location. While "Use phone location" is on and a fix newer than 30 minutes is held, the fix wins and the widget says "Phone location"; otherwise the synced place shows. A fix replaces the one in use only when it is more than 2 km from it, and only then is the forecast refetched. A place chosen on any device is still saved as the synced place. The fix is held in memory only, so after a restart weather starts from the synced place.
- `PhoneFormat`: text for coordinates, speed, altitude, steps, signal.

**Runtime:**

- `PhoneSensorService`, registered before `LinkService` in `HudServices.CreateAll`, with an `IPhoneSource` (the link in the app, a simulated source in scene tests). It sends `sensors.sub` for the groups the visible widgets need, and re-sends on rebuild and reconnect. A toggle counts only while its widget is on the HUD: heading while a heading strip is visible and phone north is on; location at the slow rate while only a weather widget needs it.
- Widgets, one file and one `WidgetRegistry` line each: **Location** (`location`: coordinates, altitude, accuracy), **Motion** (`motion`: speed, steps), **Phone** (`phone`: phone battery, network and bars). Without a phone each shows "No phone". Forms and minimum sizes are set by the builder within the existing section sizes.
- `HeadingWidget` reads the effective north and shows its source; `WeatherService` and `WeatherWidget` read the effective location and label it "Phone location".
- `PhoneSettingsPage`, after the PC page: pair by camera or typed code, reconnect, forget, **Use phone location**, **Use phone north**. The two toggles are headset-only settings in `AppState` (on by default), not synced, like `NorthYawDegrees`.
- `PairMode`, `PairOverlay`, `LinkEnd` and `PairingForm` take their wording from the peer kind. Scanning a phone's code from the PC page, or the reverse, is refused with a plain sentence.
- A notice shows on "Phone connected" and "Phone disconnected".

## TypeScript

- `packages/schema`: id prefix, the optional message fields, a schema for the sensor messages, the three widgets in `WIDGET_IDS`, contract tests, vector tests.
- `packages/core`: the PC accepts and stores revisions whose `d` is `ph_`; the simulated headset (`src/sim`) understands `kind`, `docKinds`, `linkMs` and the sensor messages so it can test a phone server; the profile ops' tests list the new widgets.
- `apps/desktop`: an icon and description for each new widget.
- **One operation list.** The phone's actions are a subset of the operations in `packages/core/src/ops`. `hud-contract.json` lists their ids under `phoneOps`; a Vitest test asserts each exists in the registry, and a Kotlin test asserts the phone's action list equals the contract's.

## Android app

`apps/android`, Gradle with Kotlin DSL, JDK 21, compile SDK 36, minimum Android 10 (API 29). Two modules:

- **`:link`**, plain Kotlin for the JVM with no Android imports, so it is unit-tested and can run on the development PC. It holds everything the protocol specifies for a server that serves the config kinds: pairing offers, the QR payload and typed code, handshake and proofs, message parsing and writing, the five document kinds with validation and cleaning, revisions, the sync index and session, the HTTP and WebSocket server with the local-address, `Origin` and `Host` rules, the sensor messages, and a `DocStore` interface with an in-memory version. Its tests read `packages/schema/vectors/*.json` and `hud-contract.json` by relative path. A `main` function starts the server with a scripted sensor source for the cross-language test.
- **`:app`**: 
  - A foreground service that owns the server and the sensors and keeps them alive in the background, with a lasting notification that says what is shared.
  - A **Share with headset** switch starts the service; it runs until switched off, in the app or from the notification's Stop action. It starts only while the app is in front, never at boot, so background-location permission is not needed.
  - Sensor sources, each started only while its group is subscribed (steps excepted): location (platform `LocationManager`, no Play Services), heading (rotation vector, plus declination from the last fix for `trueDeg`), steps, battery, signal.
  - A SQLite `DocStore` in app-private storage. The pairing secret is stored there too, with backup turned off.
  - Compose screens: **Pair** (QR code and typed code, forget), **Status** (link state, live readings, permissions, a switch per sensor group, the Align button), **HUD** (active profile, preferences, weather place), **Notes** (lists, add, edit, tick, clear done), **Timer** (start, pause, reset, presets, mode).
  - The address in the QR code comes from the hotspot or Wi-Fi interface, never a mobile-data interface. A warning shows when the phone is on a network that is not its own hotspot, because traffic is not encrypted. On such a network location is withheld from the headset unless the owner turns on "Share location on Wi-Fi networks" (off by default).
  - Permissions are asked when the matching switch is first turned on, with a sentence saying why: fine location, activity recognition, notifications.
- `apps/android/CLAUDE.md` and `README.md` describe commands and rules.

## Constraints

- Root and `apps/vr` `CLAUDE.md` rules apply: contract file first, then every language; files under about 300 to 400 lines; logic in `Hud.Core` with tests; widgets one file and one registry line; C# 9; never log a secret, a body, or (new) a location.
- Only one Unity process and one `pnpm install` at a time.
- Shared code is extracted on the third real repetition. The Kotlin protocol code is a third implementation of one written contract, held in step by the shared vectors, not a copy to merge.

## Verification

- `pnpm typecheck && pnpm test`.
- `cd apps/android && ./gradlew test assembleDebug`.
- `apps/vr/tools/test.sh` and `tools/test.sh PlayMode`. New EditMode tests use two fake peers: fan-out of a local edit to both, forwarding with the revision unchanged, a single clock authority, the kinds filter, no picture request to a phone; plus `NorthCorrection`, `PhonePlace`, `PhoneMonitor` staleness and the contract match.
- Cross-language: the Kotlin `:link` server runs on the PC and the simulated headset pairs by code, resumes, syncs each of the five kinds both ways, has a scan document refused, and receives `sensors.data` after `sensors.sub`. It is a separate script outside the default gate because it needs a JVM build.
- Only hardware can show: installing on a phone, permissions, pairing by QR from a phone screen, hotspot addresses, real readings, the service surviving in the background, and everything inside the headset. The owner gets a checklist.

## Builder's calls (not chosen by the owner)

- `ph_` ids and a `kind` field, in place of giving the phone a `pc_` id.
- `docKinds` in `welcome`; `linkMs` in `ping`; the PC as clock authority whenever it is paired.
- A subscription message with a slow location rate, so unused phone sensors stay off; steps as the stated exception.
- An address history and a gateway fallback so the headset finds the phone on its hotspot without pairing again.
- Align from the phone as its own message; pressure and light left out; sharing started by a switch, never at boot.
- Headset, PC and phone are updated together; no support for a phone beside an older PC build.
- Phone location and north are runtime overrides with two headset-only toggles, on by default.
- North from an explicit Align plus slow correction from walking course.
- A 2 km threshold before weather follows a new fix.
- Platform location API in place of Play Services; SQLite for the phone's copy; minimum Android 10.
- A warning on networks other than the phone's hotspot, and location withheld there by default, in place of encryption.
- Shipped profiles are unchanged; the new widgets are added by the wearer.

## Left to the builder

Library choices in the Android app (server, JSON, QR drawing), widget minimum sizes and layouts, exact wording, the course-correction constants, the screen layout of the phone app, and how the coordinator is split across files.

## Built, and what is next

**Built.** Everything in the sections above: the protocol additions, the headset's two links and phone widgets, and the Android app (`:link` and `:app`). Nothing has run on a phone or a headset.

**Verified by** the TypeScript gate, Unity EditMode (1132 tests) and PlayMode (100 tests), 238 `:link` and 86 `:app` tests, the cross-language test (8 cases), a debug APK that builds, and two independent reviews.

**Follow-ups, in order:**

1. Encrypt and sign link traffic after the handshake.
2. Fix the revision-repair weakness for two servers (protocol section 10).
3. The later projects listed under Non-goals: camera video on a floating panel; notifications, calls and messages; media controls; calendar; the phone as keyboard, trackpad or dictation mic; alarms that sound on the phone; Scan descriptions through the phone; waypoints and a breadcrumb trail; a visual profile layout editor on the phone; changes to shipped profiles; Play Store release.
