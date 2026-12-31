# Android companion: adversarial review and improvement

Date: 2026-12-31. Follows `2026-12-30-android-companion-design.md`, merged as `07bf0d8`.

## Intent

The first version of the phone companion was built and tested without a phone or headset. Before the owner tries it on hardware, attack it: find the defects a hostile reader would find, prove each one, fix it, and close the small gaps the first build left open.

## Owner's decisions

| Topic | Decision |
| --- | --- |
| Where | A new worktree and branch (`feature/android-review`) off `feature/gamedev-improvements`, after merging the first build |
| Scope | `apps/android`, plus the headset's phone link and phone feed, and protocol section 12 |
| Fix policy | Fix every confirmed finding. A finding is confirmed by a failing test first; one that cannot be reproduced is listed, not patched |
| Improvements | Close the known limits; harden the server against a hostile device on the same network |
| Second opinion | One-shot Codex prompts, with the files passed on stdin |

## Goals

- Every confirmed finding has a regression test that failed before its fix.
- The phone's server survives malformed, oversized, slow and flooding clients, and pairing codes cannot be guessed at a useful rate.
- The known limits in `apps/android/README.md` are closed or have a recorded reason to stay.

## Non-goals

- Encrypting the link (still follow-up 1; reviewers are told not to report it).
- New features: camera, notifications, media.
- The TypeScript packages, the three widgets' looks and the settings page, except where a fix on the wire contract must be made in all three languages.

## Anti-goals

- A fix without a proven cause. No "defensive" patches for findings nobody could trigger.
- A change to the wire contract that an already-paired PC companion cannot read.

## Approaches

| Approach | Trade-off | Verdict |
| --- | --- | --- |
| Reviewers by lens, then proof-first fixes | Independent readers per area (sync, hostile network, wire, app runtime, UI state, headset), Codex on the same bundles, one merged and deduplicated findings list, then one worker per finding group: failing test, cause, fix | Chosen. Matches the fix policy and keeps reviewers unanchored on each other |
| Fuzz and attack harness first | Builds a hostile client that fires bad traffic at the Kotlin test server; finds only what the harness can reach | Used as one part (the hostile-network group writes such tests), not the whole method |
| One deep reviewer, file by file | Coherent, but one reader's blind spots stay blind | Rejected |

## Method (builder's calls)

1. **Review wave.** Read-only subagents, one lens each, briefed with the code and the protocol but not with each other's conclusions or the first review's findings. Codex gets the same areas as six bundles.
2. **Triage.** The primary agent merges and deduplicates the findings, drops what the code already rules out, and groups the rest by owning files.
3. **Proof, then fix.** Each worker follows the systematic-debugging order: reproduce with a failing test, trace to the cause, one fix per cause, test passes, nothing else breaks. A finding that resists reproduction comes back marked unconfirmed.
4. **Known limits.** Creating a notes list on the phone; one atomic "edit this line if it still reads X" action in `:link` so the Notes screen stops repeating line rules; the pre-sync delete at t=1; the hotspot check's unseen-interface case.
5. **Checks,** run by the primary agent, one at a time: `./gradlew :link:test :app:testDebugUnitTest assembleDebug`, `pnpm typecheck && pnpm test`, `pnpm test:phone-link`, `apps/vr/tools/test.sh` and `tools/test.sh PlayMode`.
6. **Close out.** Merge into `feature/gamedev-improvements`, remove the worktree. Nothing is pushed without a yes.

## Left to the builder

Severity calls, how findings are grouped, and which unconfirmed findings are worth a note in the README.

## Outcome

### How the review ran

Ten reviewers each took one lens: sensors and privacy, screens, the headset's phone feed, test gaps and duplication, pairing end to end, the app's service lifecycle, a hostile device on the network, parity between the three wire implementations, sync, and the headset with two links (PC and phone). Codex (a second model, run as one-shot prompts) read six bundles of code in nine prompts, three of them reruns. After the phone's server was rewritten, it got one more Codex prompt and a second review by Opus.

### What was found and what happened to it

"Fixed" means a test failed before the fix, except where a note says otherwise. "Unconfirmed" means it needs a device or could not be triggered in a test.

| Severity | Fixed | Not a bug after tracing | Unconfirmed, needs a device | Confirmed, not patched |
| --- | --- | --- | --- | --- |
| High | Endless request headers could exhaust memory; silent sockets were never closed | Bodies of refused requests held in memory, as described (the new server refuses and closes them anyway) | None | None |
| Medium | One device could take every waiting place; the server listened on mobile data; phone defaults could overwrite a headset document the phone had refused; a phone-made timer kept old link times; a QR code kept old addresses; the headset showed an hours-old position as current; a phone without a step counter showed 0 steps | "Steps since" using the phone's clock | None | None |
| Low | The pairing screen, Notes screen, Status and HUD screen, sensor, link-time and wire findings in the commits from `aa5a5f8` to `c7668c3` | Nine wire parity claims; several sync and server claims from Codex | Wake lock held only while connected; signal reading after a data SIM switch; notification wording when the location type is refused; Undo after rotation; typing with an on-screen keyboard | The headset names itself before proof; a failed "sharing off" write; start-up waiting on the database |

Two fixes were checked by reading only, because no JVM test can recreate them: keeping the action across a rotation during the notification question, and keeping the Notes screen's state across process death.

The headset naming itself before the server has proved itself was left as it is. Fixing it needs both servers (PC and phone) to keep the paired name when a headset resumes, loses the app version, and still leaks the stable `deviceId`, which the protocol requires. It is recorded in protocol section 10.

Also left alone: two sync behaviours that the PC shares (a manifest reply can split related documents across batches, and an equal revision can be echoed back); claims with no realistic trigger; and one possible narrow window where a list rename and a profile change could be sent apart, which no test has shown.

Of the known limits this review set out to close: note lists can be created, renamed and deleted on the phone; `PhoneActions.changeSeenLine` replaced the screen's copy of the line rules; a delete made before the first sync is no longer aged out; and the hotspot check now needs positive evidence. What remains of the last is listed in `apps/android/README.md`.

### What Codex added, and where it was wrong

It added findings the other reviewers did not report or did not act on, among them: typing lost while a save was pending, a failed read ending the app, the brightness slider staying put after a failed save, place search results shown under another query, a position without a fix time never expiring, and the list lookup falling back from id to name. It agreed independently on the unbounded sockets and the hotspot blind spot.

It was wrong repeatedly in saying code would not compile. It refused one server prompt as worded, and two other first attempts came back garbled; all three were rerun. On the rewritten server its claims held up better: see the next section.

### The rewritten server, second round

The server that replaced Ktor's HTTP handling was new code, so it was reviewed again before it was trusted. Each claim was again proven by a failing test before its fix.

| Claim | From | Result |
| --- | --- | --- |
| A WebSocket frame whose 64-bit length has its top bit set passes Ktor's size check and is buffered without limit, before pairing | Opus | Proven: the test stopped sending at 128 MiB and the old code had taken all of it. `FrameGuard.kt` now applies the limits before Ktor; about 2.5 MiB, mostly kernel buffers, is written before the reset shows |
| An error other than an ordinary exception ends the accept loop while the status still says listening | Opus | Proven and fixed |
| Eight addresses, or a stranger at the headset's own address, hold every waiting place | Opus, Codex | Proven and fixed: when nobody can be evicted by the fairness rule, the oldest connection past its grace (2 s without a `hello`, 10 s after one) gives up its place. Protocol 4.1 says the same |
| A control byte inside a header line hides `Origin` from the checks | Codex | Proven (the upgrade answered 101) and fixed: now 400 |
| A connection closed to make room can still finish authenticating | Codex | Partly right. The real window was while the pairing was being saved; a place is now claimed first |
| A cancelled stop leaves old connections alive | Codex | Proven and fixed |
| Loose checks of the upgrade's key and version | Codex | Proven and fixed |
| The close deadline can be cancelled with its socket | Codex | Not a bug; a test that passed before any change is kept |
| `Content-Length: 00` is refused | Codex | True and left: no real client sends it |

A test now also connects through this machine's own network address, so the rule "reached on an address the app offers" is tested for acceptance as well as refusal.

### Still open

- An attacker who keeps opening new connections can still compete for a freed waiting place. The cheap, indefinite block is gone; an active flood is not.
- The 10 s grace after `hello` assumes the headset derives a typed code's key faster than that. It has not been timed on the headset, and matters only while all 8 places are taken.
- Everything in `apps/android/README.md` under "Known limits" that says untested, and the whole on-phone checklist: nothing in this review ran on a phone or a headset.
- Encrypting the link remains the next project.
