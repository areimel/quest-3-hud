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
