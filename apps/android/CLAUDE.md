# CLAUDE.md (apps/android)

Guidance for Claude Code when working on the Android companion. The root `CLAUDE.md` covers the whole repo. Every path and command below is relative to `apps/android` unless it says otherwise, and `PRD.md`, `docs/` and `packages/` are at the repo root.

## Overview

A Kotlin app for Android 10 (API 29) and newer that pairs with the Quest 3 HUD. The phone takes the server role of the link (`docs/companion/protocol.md`, section 12): the headset connects, syncs profiles, notes, timer, weather place and preferences, and reads the phone's sensors. Design: `docs/superpowers/specs/2026-12-30-android-companion-design.md`. `README.md` has the owner's first-run checklist. Nothing has run on a phone or a headset yet.

## Environment

- JDK 21, Android SDK with platform 36 (`ANDROID_HOME`, or `local.properties`, which git ignores). Use the Gradle wrapper. The code targets Java 17 bytecode.
- The machine has 13 GB RAM: **one Gradle build at a time**. Agents share a lock and do not start a second build.
- `--offline` works once the dependencies are cached.
- Claude cannot see the phone or the headset. End each feature with a short checklist of what the owner should see and try.

## Commands

| Command | Purpose |
| --- | --- |
| `./gradlew :link:test` | Protocol, documents, store, sync and server tests |
| `./gradlew :app:testDebugUnitTest` | App unit tests (plain JVM) |
| `./gradlew assembleDebug` | Build the APK at `app/build/outputs/apk/debug/app-debug.apk` |
| `./gradlew :link:installDist` | Build the test server in `link/build/install/link/` |
| `pnpm test:phone-link` (repo root) | Simulated headset against the test server. It builds the server only if it is missing, so run `:link:installDist` again after Kotlin changes |
| `adb install -r app/build/outputs/apk/debug/app-debug.apk` | Install on a connected phone |

The test server alone listens on 127.0.0.1:

```sh
./gradlew -q --console=plain :link:run --args="--port 0 --code 7K3M9QXT --data-dir /tmp/q3hud-phone"
```

It prints `READY <port>`, then takes one command a line: `put <docId> <body JSON>`, `get <docId>`, `align`, `quit`.

## Architecture

```
link/   plain Kotlin/JVM, under link/src/main/kotlin/com/areimel/quest3hud/link/
  contract/  constants from hud-contract.json, JSON reading, the log interface
  wire/      link messages and sensor messages: read, check, write
  pair/      offers, QR payload, typed code, proofs, local-address rules
  docs/      the five document kinds: defaults, cleaning, validation, codec
  store/     DocStore, the in-memory store, revisions
  sync/      sync session, outbox, batching, link clock, sensor feed
  server/    our own TCP accept and request head, WebSocket links, the test server's main
  actions/   the phone's edits (the ids in phoneOps and screen-only forms), and place search
app/    Android, under app/src/main/kotlin/com/areimel/quest3hud/phone/
  (root)     PhoneApp builds the one object graph; AppContracts; MainActivity
  net/       picks the addresses the headset is told, watches the network
  sensors/   the sensor sources, the run plan, the location-sharing rule
  service/   the foreground service, its notification, the sharing switch
  store/     SQLite DocStore, pairing record and settings
  ui/        Compose screens: status/, hud/, notes/, timer/, pair/
```

## Rules

- **Contract first.** The wire is `docs/companion/protocol.md`; names, limits and enum values are `packages/schema/hud-contract.json` and `vectors/`. Change those first, then TypeScript, C# and Kotlin. `ContractTest` checks `Contract.kt` against the contract.
- **`:link` has no Android imports.** Use no `java.*` API newer than Android 10. JSON is the `JsonElement` tree, read with `contract/JsonRead.kt`; no `@Serializable`.
- **Tests find repo files by relative path** (`RepoFiles`), including `packages/schema/vectors` and `hud-contract.json`. Never an absolute path.
- **One operation list.** The phone's action ids equal `phoneOps` in the contract and mirror the operations in `packages/core/src/ops` (same input, output and rules).
- **Never log** a secret, code, proof, QR text, message body or location. `LinkLog` takes ids, codes and counts only. No `toString()` of a body or reading in an exception.
- **No Google Play Services.** No background-location permission and no phone-state permission.
- **The service starts only from the app**, never at boot: by the Share with headset switch (showing a pairing code turns it on too; sharing turned on only for that stops when the code is cancelled or runs out unused, and is not saved until a headset pairs, `PairingOnlySharing`), or when the app comes back to the front with the switch left on.
- **A sensor runs only while its group is subscribed**, its switch is on and its permission is held. Steps are the exception: the counter runs while the phone is sharing.
- **Location is withheld on shared Wi-Fi** unless "Share location on Wi-Fi networks" is on (`locationSharingAllowed`). Joined to Wi-Fi counts as shared, also while the hotspot is on. The hotspot counts only on positive evidence: the interface's name (`AddressPicker.HOTSPOT`); anything unsure is shared Wi-Fi.
- **Screens act on what was seen.** A notes line is changed with `PhoneActions.changeSeenLine`, and a list is renamed or deleted by exact id (`renameListById`, `deleteListById`). The id-or-name lookup is only for the operations.
- Versions are in `gradle/libs.versions.toml`; compile SDK stays 36.
- Files stay under about 300 to 400 lines. Extract shared code on the third real repetition.

## Gotchas

- The server's front door is ours: `FrontDoor.kt` accepts TCP, `RequestHead.kt` reads the request, `Places.kt` shares out sockets and unauthenticated places per address, `OfferedAddresses.kt` refuses addresses the phone does not offer. Ktor only frames the WebSocket after the upgrade. `FrameGuard.kt` applies the frame size limits before Ktor sees a byte, because Ktor's own check passes a 64-bit length with its top bit set. Do not let the HTTP library parse requests again, and do not remove the guard. The accept loop must survive any `Throwable`; a place is claimed before a link is activated and a claim fails if eviction won. `HostileSocketTest`, `FrameLimitTest` and `CrowdTest` hold these down with raw sockets.
- A test must never hold the store's exclusive lock on one thread while another thread reads the store without a timeout. It deadlocked a test run that held the shared Gradle lock.
- Wrap Gradle test runs in `timeout`.
- A store transaction that throws must take back its writes. Android rolls the outer transaction back with a failed nested one, so `TransactionalDocStore` keeps its own undo list per level. `DocStoreContract` is the test both stores pass.
- `LinkServer` loads the stored pairing in its constructor, so `createAppGraph` builds it on the disk thread while the main thread waits.
- The clock offset is saved on the disk thread: the clock is read inside database transactions, and writing there could deadlock.
- The test server reads stdin and writes stdout as UTF-8 whatever the locale says; keep both explicit.
- `removeLast` on a list can bind to a method older Android versions lack. Use `removeAt(lastIndex)`.
- A hotspot that starts or stops gives no network callback, so `NetworkWatcher` also polls while sharing.
- Android refuses the location type of the foreground service without the permission or out of front; the service then keeps the `connectedDevice` type only.
- The slow location rate is by time (5 minutes), not distance, so a phone at rest still sends fresh fixes. The interval is the contract's `slowLocationIntervalMs`.
- The shipped profiles are copied from `apps/vr/Assets/Hud/Resources/hud/profiles` into `:link`'s resources at build time. Keep no second copy.
