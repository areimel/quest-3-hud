# PC companion app and monorepo: design

## Context

The Quest 3 HUD can only be managed from inside the headset. The owner wants a Linux desktop app (Mac and Windows later) that pairs with the headset by QR code, edits profiles, widget content and the Scan catalog, and supplies off-device AI. Everything the GUI does must also be available from a CLI and an MCP server. The repo becomes a monorepo so the VR app, desktop app and later an Android app and docs site share code and stay in step.

Target: a working MVP ready for testing and demos, on branch `feature/pc-companion-app`. It is proven first against a simulated headset, then on the real one.

What exploration found, which shapes the design:

- The headset app is only an HTTP client. It has no pairing, sync, QR reading or device identity, and it reads its files once at startup, so remote edits must be applied in memory through a new headset service.
- The headset's Scan server protocol is OpenAI-style (`GET /v1/models`, `POST /v1/chat/completions`), so the PC can serve it with no protocol change.
- Scans have no editable field; note lists have no ids; nothing carries a revision. Small headset schema additions are needed.
- The Electron template (`areimel/electron-app-template`) gives a secure shell, typed IPC, a `node:sqlite` store, logging, Vitest, Playwright and deb packaging, but no Tailwind, shadcn/ui, AI, CLI, MCP or local server.
- `PRD.md` lists a PC companion and QR tools as non-goals and says all data stays on the headset. It must be updated.

## Decisions (owner's answers)

| Topic | Decision |
| --- | --- |
| Database | SQLite through `node:sqlite`, with Drizzle for schema and migrations |
| Sync | Live two-way over the local network; newest edit wins per document; PC keeps a full offline copy |
| Desktop UI | Keep the template's shell; rebuild the renderer in Tailwind v4 and shadcn/ui |
| GUI, CLI, MCP | One shared core with one operation list, behind a local service |
| AI features | Scan describer for the headset, chat assistant with HUD tools, re-describe and enrich scans |
| AI providers | Anthropic, OpenAI, and any OpenAI-compatible local server; user's own keys |
| Repo layout | Unity project moves to `apps/vr`; pnpm workspaces at the root |
| Profile editor | Visual visor layout with drag and drop |
| Pairing | QR scan (ZXing.Net on the headset) plus a typed-code fallback |
| Link security | One-time paired secret, signed handshake, plain WebSocket on local addresses only |
| Scan editing | New notes and tags fields; name, category, summary and details editable; deletes sync both ways |

Calls made by the builder, not chosen by the owner:

- The CLI and MCP server are one binary, `hud`, with `hud mcp` starting the MCP server on stdio.
- Linux packages: `.deb` and AppImage. The template's updater is removed for the MVP.
- Default models: a Claude Haiku model for scan descriptions and a Claude Sonnet model for chat, both changeable in settings.
- AI keys are encrypted with Electron `safeStorage` when the desktop app hosts the service. A headless service reads them from environment variables.
- Themes are chosen, not edited, on the PC.
- Not synced: the headset's north calibration, weather cache, and Scan server address and key (pairing sets those).
- The typed-code fallback is weaker than the QR route (a short code, valid five minutes, three attempts). The design doc will say so.

## Approaches considered

| Question | Chosen | Others, and why not |
| --- | --- | --- |
| Database | SQLite + Drizzle | PGlite: one process at a time and replaces the template's store. Postgres server: users must run one |
| Sync | Live two-way, newest edit wins | Headset as master: nothing editable while it is off. Manual push and pull: not live, easy to overwrite |
| UI | Template shell, renderer rebuilt in shadcn/ui | shadcn beside the template's components: two styling systems. Template UI as is: not the requested stack |
| CLI and MCP | Shared core behind a local service | App must be running: commands fail when closed. Direct database access: no live link to the headset |
| Repo | Unity moved to `apps/vr` | Unity at the root: no move, but the root mixes Unity folders with the workspace for good |

## Layout

```
apps/vr/        Unity project (Assets, Packages, ProjectSettings, tools), its CLAUDE.md
apps/desktop/   Electron app from the template
apps/android/   placeholder README
apps/docs/      placeholder README
packages/schema/  zod schemas and limits mirroring Hud.Core, sync and pairing message types,
                  handshake maths, hud-contract.json, test vectors, shipped profiles and themes
packages/core/    operation registry, Drizzle store, sync engine, link server, describer endpoint,
                  AI (Vercel AI SDK), service host and socket client, simulated headset
packages/cli/     `hud` binary: commands and MCP tools generated from the operation registry
docs/             design docs (root), PRD.md and root CLAUDE.md stay at the root
```

## Design

### One operation list

`packages/core/src/ops/` holds every action as `{ name, summary, input (zod), output (zod), mutates, destructive, run }`, for example `profiles.addWidget`, `notes.setLine`, `catalog.update`, `pair.start`, `ai.describeScan`. Four surfaces are generated from it, never hand-written per operation:

- Desktop: one IPC channel `ops:invoke` and one event `ops:changed`, added with the template's `shared/ipc` pattern.
- CLI: `hud <group> <verb> --flags`, flags derived from the zod input, `--json` output.
- MCP: one tool per operation, same schemas.
- Chat assistant: the same operations as AI SDK tools; destructive ones ask for confirmation.

A parity test fails if an operation is missing from any generated surface.

### The local service

One service per user owns the database and the headset link. The desktop app hosts it in its main process; if the app is closed, `hud` starts it headless (`hud service`). Whoever starts first hosts; everyone else connects over a Unix socket in the user's runtime folder. The desktop main process uses the same `ServiceClient` interface either way (in-process or socket), so the GUI works whether it hosts or joins.

### Store

Drizzle over `node:sqlite` (no native module), through Drizzle's `sqlite-proxy` driver because Drizzle 0.45 has no `node:sqlite` driver. Tables: `documents` (id, kind, json, revision, updated time, origin device, deleted flag), `devices`, `scan_pictures` (file path, hash), `chat_threads`, `chat_messages`, `settings`. The template's migration runner (`electron/store/migrations`) and Electron-free `sql/*` code are reused where they fit and moved into `packages/core`.

### Sync

- Documents: `profile/<id>`, `notes/<listId>`, `timer`, `weather`, `prefs`, `scan/<id>`. Each has a revision (edit time in ms plus device id as tie-break) and deletions leave a tombstone.
- On connect both sides exchange `{ id: revision }` and send whatever the other lacks; after that each change is pushed as it happens. Scan pictures travel over HTTP with a signed header.
- The handshake measures clock offset so timer times agree.
- Validation uses the headset's own limits (30 lines, 80 characters, 24-character names, `ProfileEditor.CanHold`, 200 scans), mirrored in `packages/schema`.

### Pairing

The desktop shows a QR code holding `q3hud://pair?...` (PC address, port, PC id, name, one-time 128-bit secret) and, beside it, the address and a short code to type. The headset connects to `ws://<pc>:<port>/link`; each side proves it holds the secret with HMAC-SHA256 over fresh nonces, and the secret itself is never sent. On success the headset saves the pairing in its private folder and sets its Scan server address and key to the PC, in the order `DescriberService.SetApiKey` requires (address, key, then enable).

### Keeping C# and TypeScript in step

- `packages/schema/hud-contract.json` lists widget ids, forms and minimum sizes, sections, limits and enum values. A TypeScript test and a C# EditMode test each assert their code matches it.
- `packages/schema/vectors/*.json` holds handshake and revision-merge cases run by both languages.
- Shipped profiles and themes stay in `apps/vr/Assets/Hud/Resources/hud/`; a script generates the TypeScript copy and a test fails when it is stale.

### Headset changes (`apps/vr/Assets/Hud`)

- `Core/Link/`: message types, handshake, revisions and merge, pairing payload parsing. Plain C#, tested.
- `Core`: `id` on note lists, `notes` and `tags` on scan entries, a `sync.json` store for revisions and tombstones (so `state.json` barely changes). `link.xml` updated.
- `Runtime/Services/LinkService.cs`: one class plus one line in `HudServices.CreateAll`. `ClientWebSocket` on a background thread, messages handed to the main thread in `Tick`. Incoming changes go through the in-memory APIs, then `MarkStateDirty()` and `Rebuild()`.
- `CatalogService`: edit, remote delete and a change event; `CatalogPanel` shows notes and tags.
- `Runtime/Modes/PairMode.cs`: an unregistered `IVisorMode` entered with `VisorModeHost.Set`, using `CameraFeeds.Create` and ZXing.Net (DLL in `Assets/Plugins`, licence in `Assets/Hud/Licenses`).
- `PairSettingsPage.cs`: Pair with PC, typed code, status, Forget PC. `SettingsPanel` (364 lines, pages listed by index in five places) is first changed so a page registers in one place.
- Risk to check early: `ClientWebSocket` under IL2CPP on Quest. Fallback is a small managed WebSocket client over `TcpClient`.

### Desktop app (`apps/desktop`)

Kept from the template: main process, window frame, typed IPC and validation, security settings, logger, settings store, Vitest and Playwright set-up, capture script, packaging. Removed: demo apps, desktop widgets, styleguide, CSS themes, `components/common`, the updater, `website/`. Added: Tailwind v4, shadcn/ui, a `@/` alias, `dnd-kit` for dragging, `qrcode`.

Screens: Headset (pairing QR, link status), Profiles (visor layout editor, widget palette, options, theme, follow, scale), Notes and lists, Timer, Weather and preferences, Catalog (grid, entry with picture, notes, tags, description, re-describe, ask about picture), Assistant (chat), Settings (AI providers and keys, service, MCP set-up snippet). The renderer still has no network access; AI streaming runs in the service and arrives as IPC events.

### AI

Vercel AI SDK with `@ai-sdk/anthropic`, `@ai-sdk/openai` and `@ai-sdk/openai-compatible`. The describer endpoint accepts the headset's exact request, checks the paired key, calls the chosen vision model and returns the `scan_description` JSON. Keys, pictures and request bodies are never logged.

## Work order and checkpoints

XL commit trail, tagged with the session slug, subjects in the repo's `type(scope):` style:

1. `docs`: design doc at `docs/superpowers/specs/2026-12-30-pc-companion-design.md`; PRD scope updated.
2. `chore(repo)`: move Unity to `apps/vr`; fix `.gitignore`, scripts, `CLAUDE.md` split; move ignored `Library/`, `Logs/`, `UserSettings/`, `Builds/` too. The owner's uncommitted `ProjectSettings.asset` change moves with the file and stays uncommitted. Gate: `apps/vr/tools/test.sh` passes.
3. `chore(repo)`: pnpm workspace, placeholders, template imported and stripped. Gate: typecheck, test, app starts.
4. `feat(schema)`: schemas, contract file, vectors, shipped data.
5. `feat(core)`: store and operations for profiles, notes, timer, weather, preferences, catalog.
6. `feat(core)`: link server, pairing, sync engine, simulated headset.
7. `feat(core)`: service host and socket client.
8. `feat(cli)`: `hud` commands and MCP server, parity test.
9. `feat(desktop)`: Tailwind and shadcn shell, navigation, Headset screen.
10. `feat(desktop)`: profile editor.
11. `feat(desktop)`: notes, timer, weather, preferences, catalog.
12. `feat(ai)`: providers, describer endpoint, catalog AI actions, chat assistant.
13. `feat(link)`: headset Core link code, schema additions, C# tests.
14. `feat(link)`: headset `LinkService`, catalog editing, pair mode, settings page.
15. `build(desktop)`: deb and AppImage, end-to-end tests, docs. Then review fixes.

## Verification

- `pnpm typecheck && pnpm test` at the root after every checkpoint.
- Contract and vector tests pass in both TypeScript and C#.
- End to end without a headset: start the service, run `hud dev fake-headset`, pair with the code, then edit a profile and a note from the GUI, the CLI and an MCP client and see each arrive at the simulated headset and back.
- Describer: post the headset's exact request body to the PC endpoint with a test picture and check the reply parses under `DescriberApi` rules.
- Playwright tests and the template's capture script give screenshots of every screen, which I review.
- `apps/vr/tools/test.sh`, then `tools/test.sh PlayMode` and a look at `Logs/shots/`, then `tools/build.sh`.
- `pnpm dist` and install the `.deb`; run `hud` from a terminal.
- With the headset connected at the end: `tools/deploy.sh`, then a checklist for the owner (scan the QR code, try the typed code, edit on each side, scan an object and see the PC's description, edit scan notes on the PC and read them in the headset).

Not provable before the headset is connected: the camera reading a QR code off a monitor, the WebSocket client on the device, and the passthrough restart when pair mode opens the camera.

## Out of scope

Mac and Windows builds, the Android app, the docs site, cloud sync and accounts, theme editing, auto-update, encrypting traffic on the local network.
