# CLAUDE.md

Guidance for Claude Code in this monorepo. Each app has its own `CLAUDE.md` with its rules; read the one for the folder you are working in.

## Layout

```
apps/vr/        Quest 3 HUD, Unity 6.3 (C#). Own guide: apps/vr/CLAUDE.md
apps/desktop/   PC companion, Electron + React + Tailwind + shadcn/ui. Own guide: apps/desktop/CLAUDE.md
apps/android/   phone companion, Kotlin + Jetpack Compose, built with Gradle. Own guide: apps/android/CLAUDE.md
apps/docs/      placeholder for a later documentation website
packages/schema/  data shapes, limits, link protocol, hud-contract.json, test vectors (TypeScript, zod)
packages/core/    operations, store, sync, link server, AI, local service
packages/cli/     hud: terminal commands and MCP server
docs/           design docs; docs/companion/protocol.md is the headset-PC wire contract;
                docs/headset-wifi/ holds the guides for installing, logs and casting over Wi-Fi
PRD.md          product source of truth (VR app, and the companion in section 11)
```

## Commands

| Command | Purpose |
| --- | --- |
| `pnpm install` | Install every Node workspace (pnpm 12, Node 24) |
| `pnpm typecheck && pnpm test` | Gate for all TypeScript; run before every commit |
| `pnpm dev` | Start the desktop app |
| `pnpm dist` | Build the Linux packages |
| `apps/vr/tools/test.sh` | Unity EditMode tests (see `apps/vr/CLAUDE.md` for the rest) |
| `cd apps/android && ./gradlew test assembleDebug` | Android tests and debug APK (see `apps/android/CLAUDE.md`) |
| `pnpm test:phone-link` | Simulated headset against the Kotlin phone server (needs a JVM) |

## Rules for the whole repo

- **One source of truth across languages.** `packages/schema/hud-contract.json` lists widgets, sections, limits and enum values; a TypeScript test and a C# EditMode test each assert their code matches it. `packages/schema/vectors/` holds handshake and merge cases both languages run. Change the contract file, then both sides.
- **The wire contract is `docs/companion/protocol.md`.** Change the document, the TypeScript and the C# together.
- **The wire contract has three implementations:** TypeScript, C# and Kotlin (`apps/android`). Only one Gradle build at a time on this machine.
- **One operation list.** Every action of the companion is an operation in `packages/core/src/ops/`. The desktop window, the `hud` commands, the MCP tools and the chat assistant's tools are generated from it. Never add an action to one surface only.
- **Shipped profiles and themes live in `apps/vr/Assets/Hud/Resources/hud/`.** The TypeScript copy is generated; a test fails when it is stale.
- **Only one Unity process at a time, and only one `pnpm install` at a time.** Tell subagents not to run either.
- **Never log or commit** a pairing secret, an AI key, a scan picture or a request body.
- Files stay under about 300 to 400 lines; extract shared code on the third real repetition.

## Git

- Stage files by name. Never commit `node_modules/`, build output, `apps/vr/Library/`, `apps/vr/Logs/`, `apps/vr/Builds/` or `*.apk`.
- Subjects follow `type(scope): summary`.
