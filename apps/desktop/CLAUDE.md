# Quest 3 HUD Companion (apps/desktop)

The Linux desktop companion for the Quest 3 HUD (`apps/vr`): pair the headset by QR code, edit HUD profiles, notes, to-dos, timer and preferences, browse the Scan catalog, and chat with an assistant. Electron 45, React 19, TypeScript strict, Tailwind CSS v4, shadcn/ui, Vite 8, esbuild (main process), vitest, Playwright. Started from the `areimel/electron-app-template` template.

**Main process** = the Node side (`electron/`). **Renderer** = the web page (`renderer/`), sandboxed and untrusted. **Preload** (`electron/preload.ts`) is the only bridge and exposes `window.app`.

## Commands (run here)

```bash
pnpm dev          # vite (first free port from 5173, or HUD_DEV_PORT) + esbuild watch + Electron
pnpm typecheck    # renderer/shared/tests tsconfig, then the electron tsconfig
pnpm test         # vitest: pure logic only, no Electron, no DOM
pnpm build        # typecheck + dist-renderer + dist-electron
pnpm test:e2e     # Playwright on the built app, in a nested display (Xephyr or Xvfb)
pnpm dist         # cli bundle + build + .deb and AppImage in release/  (dist:win, dist:mac: configured, never run)
node scripts/capture.mjs --out shot.png     # screenshot, see "Screenshots"
node scripts/make-icons.mjs                 # regenerate icons (ImageMagick `convert`)
```

Before a commit: `pnpm typecheck && pnpm test`, and check the exit status itself (piping through `tail` or `grep` hides a failure).

## Layout

```
electron/     main.ts window.ts menu.ts menuTemplate.ts windowActions.ts preload.ts devCapture.ts
  ipc/        handle.ts (handle, emit), validate.ts (v.*), app data ops settings, index.ts (registerIpc)
  service/    the companion service (@quest3hud/core): companion.ts (host or join), serviceCore.ts
              (state, reconnect), opCall.ts (checks on a page's call), cipher.ts (safeStorage)
  store/      the app's own settings and window state, export/import of the settings
  features/   appProtocol + appServe + scanPicture (serve the page and pictures), deepLink, files (dialogs), tray, logger, links
shared/       imported by both sides; never imports electron or React
  brand.ts    name, ids, scheme, env prefix, links: the one rebrand file
  ipc/        define.ts, one channel file per part, index.ts (IPC map and types), bridge.ts (window.app)
  commands.ts menuModel.ts settings.ts csp.ts scanPicture.ts isObject.ts
renderer/     main.tsx, shell/ (AppShell, TitleBar, WindowControls, AppSidebar, CommandPalette, ErrorBoundary,
              useShell, shellModel), screens/<name>/ and screens/registry.ts, components/ (Screen, EmptyState,
              LoadFailed, ConfirmDialog, SettingsCard, StatusPill, VisorMark, QrCode, ui/ = shadcn), data/ (see "Data"), hooks/, lib/, styles/theme.css
tests/  e2e/  scripts/  build/ (icons)
```

## Adding a screen

1. `renderer/screens/<name>/<Name>Screen.tsx`, default export, wrapped in `<Screen title description actions>`.
2. One line in `SCREENS` in `renderer/screens/registry.ts` (plus its lucide icon import).

```tsx
{ id: "maps", label: "Maps", icon: Map, component: lazy(() => import("./maps/MapsScreen")) },
```

The sidebar, router, command palette, Go menu (Ctrl+1..9 by order) and deep links (`quest3hud://open/<id>[/<itemId>]`) read that list. A screen receives `ScreenProps` (`itemId`, `navigate(screen, itemId?)`). The first entry is the start screen; `placement: "footer"` puts it under the status pill.

- **Toasts:** `import { toast } from "sonner"`. **Confirmations:** `components/ConfirmDialog`. **A failed load:** `components/LoadFailed`.
- **Headset status:** `useLinkStatus()` gives `unknown`, `unpaired`, `offline` or `connected` (with `deviceName`, `lastSyncMs`), live.
- **App settings** (appearance, tray): `useSetting(key)`. A new key goes in `shared/settings.ts` (type, default, heal). They are this app's own; everything else is read and changed through "Data".

## Data

Every screen reads and changes HUD data through the service's operations (`packages/core/src/ops`), by three hooks in `renderer/data/`:

```tsx
export default function ListNames() {
  const { data } = useOp("notes.lists");              // { data, error, loading, refresh }
  const rename = useMutation("notes.renameList");     // { run, pending, error }; failures toast
  return data?.lists.map((list) => (
    <NameField key={list.id} name={list.name} save={(name) => rename.run({ listId: list.id, name })} />
  ));
}
function NameField({ name, save }: { name: string; save(name: string): Promise<unknown> }) {
  const draft = useDraft(name, save);                 // { value, set, bind, flush }
  return <input value={draft.value} onChange={(e) => draft.set(e.target.value)} {...draft.bind} />;
}
```

- `useOp(name, input?, { invalidatedBy?, keepPrevious? })` refetches when its group or documents change. `input: null` waits. `data` stays during a refetch; show a skeleton only while `loading`.
- `useMutation(name, { silent? }).run(input, { onEvent? })` never rejects: it resolves `undefined` on failure. `invokeOp(name, input?, { onEvent? })` is the plain call, rejecting with `OpError`. `useOpEvents` hears streamed events; `useService()` gives `{ state, serviceRole, canStoreKeys, reason, retry }`.
- `useDraft(value, commit, { delayMs })` is for text fields and sliders: it saves after a pause and never overwrites a field being edited. Return `run`'s promise from `commit`, and `key` the component by the item's id.
- Pictures: `<img src={scanPictureUrl(scanId, version)}>` (`shared/scanPicture.ts`), only when the scan `hasPicture`.
- **Never value-import `@quest3hud/core` in the renderer** (`import type` only; `ops/errors` is the exception), or Node code lands in the page.
- **No server state in component state** beyond a draft. **All changes go through operations.**
- Try a screen against a simulated headset with `hud dev fake-headset` (`packages/cli`). Set `HUD_HOME=<dir>` for both to keep your real data out of it.
- `serviceRole: "client"` means another process hosts the service: keys cannot be saved from the app (`canStoreKeys` is false).

## Adding an IPC channel

1. Declare it in `shared/ipc/<part>.ts`: `"part:verb": invoke<[args], Result>()` or `event<Payload>()`. A new part also goes into `IPC_PARTS` and `IPC` in `shared/ipc/index.ts`.
2. In `electron/ipc/<part>.ts`, `register()` calls `handle(channel, validator, fn)`; list it in `electron/ipc/index.ts`. Every argument gets a `v.*` check.
3. The page calls `window.app.invoke(channel, ...args)`, listens with `useAppEvent`; main pushes with `emit`.

`app:*` also holds `menu:`, `window:`, `log:` and `links:`. Never add a channel that takes a path, a URL or a command from the page.

## Rules

- **Layering:** `shared/` imports neither electron nor React; `electron/` never imports from `renderer/`.
- **Pure logic in tested modules** (`*Model.ts`, `*Core.ts`, `*Shape.ts`); components and hooks stay thin. A main file that imports `electron` keeps its pure part in a sibling so vitest can load it.
- **One source of truth:** brand in `shared/brand.ts` (`tests/brand.test.ts` checks `package.json` and `electron-builder.yml`), channels in `shared/ipc/`, commands in `shared/commands.ts`, screens in the registry.
- **Colour:** only `renderer/styles/theme.css` holds raw colours (`tests/theme.test.ts`). Use the shadcn tokens plus `live` (amber) and `signal` (bright teal). `WINDOW_BG` in `shared/settings.ts` must equal `--background`. Dark is the default; `.dark` is set on `<html>` before first paint.
- **Fonts** are bundled from `@fontsource` (Saira headings, IBM Plex Sans body, IBM Plex Mono readouts); no CDN, no `data:` fonts.
- **shadcn:** `pnpm dlx shadcn@latest add <name>` writes to `components/ui/` (class merger: the `cn` package, also re-exported by `@/lib/utils`). `components/ui/sonner.tsx` was edited to drop `next-themes`. `@/` is `renderer/`.
- **Files** under about 300 lines (vendored `components/ui` aside); reuse before writing; extract at the third use.
- Sentence-case copy; visible keyboard focus; respect `prefers-reduced-motion`.

## Security

- The renderer is sandboxed, context-isolated, without Node integration. Only the main window's top frame may call a handler.
- The packaged page is served from `quest3hud-app://renderer/` (never `file://`), confined to `dist-renderer`. CSP (`shared/csp.ts`): everything from `'self'`, `connect-src 'none'`, so **all network access belongs to main**.
- No permissions but `fullscreen`; no navigation, popups or webviews.
- Files come from dialogs in main; the page never supplies a path. `links:open` takes a key of `brand.links`.
- `log:write` is capped (2000 characters, 20 a minute). SQL is never built from page input.
- `ops:invoke` takes a name and an input from the page: the name must be a desktop operation not in `MAIN_ONLY` (`service/opCall.ts`: operations that take a path; `catalog.export` runs through `catalog:export`, which asks for the folder in main), the input plain JSON of at most 1 MiB, and the service validates it. It answers `{ ok: false, error }` rather than throwing.
- Scan pictures come from `quest3hud-app://renderer/scan-picture/<id>`: only a safe id, resolved by `catalog.picture`, always sent as `image/jpeg`.

## Stored data

The app's own files are in Electron's `userData`: `settings.json` `{version, values}`, `window-state.json`, `logs/main.log`. Reads go through `heal()`; a damaged file is moved aside, a newer-version file is never overwritten. HUD data (profiles, notes, catalog, keys) belongs to the companion service in `~/.local/share/quest3hud` (`HUD_HOME` moves it). Export, import and reset in the app cover `settings.json` only.

## Packaging

`electron-builder.yml`, `build/linux/`. The `.deb` installs to `/opt/Quest 3 HUD Companion/`.

- **The `hud` command** is `resources/cli/hud.cjs` (the CLI bundle) run by the app's Electron with `ELECTRON_RUN_AS_NODE=1` through `resources/cli/hud`. `/usr/bin/hud` is a file of the package (`deb.fpm`), so removal needs no script. It names the install folder, so it follows `productName` (`tests/main/packaging.test.ts`).
- **The AppImage has no `hud`:** its files are mounted at a new path each run. `mcp:command` answers `null` there.
- **No `node_modules` ship:** esbuild and Vite bundle everything. A new dependency that must stay external needs a `files` change.
- **Keep `npmRebuild: false`**, or electron-builder runs the package manager.
- **No `linux.mimeTypes`:** `protocols` registers the scheme, and a list there gets one extra copy per target.
- **Never `app.quit()` after holding a quit in `will-quit`:** Electron may drop it and leave a process with no window. Use `app.exit(0)`.
- **Trying a build without installing:** `dpkg-deb -x release/*.deb <dir>`, or `<file>.AppImage --appimage-extract`. The extracted app needs `--no-sandbox` on Ubuntu 24.04 (the installed package adds an AppArmor profile). Run it on the nested display with a temporary `HOME` and `HUD_HOME`: a packaged app registers itself as the `quest3hud://` handler.

## End-to-end tests

`e2e/app.ts` launches the built app on the nested display with a throwaway profile and `HUD_HOME`. `e2e/headset.ts` adds a simulated headset in the test process (`bench`, `paired()`), on an ephemeral port set through `link.setPort`. The app must end by `app.exit` in `will-quit`: a second `app.quit()` there can be dropped (`e2e/quit.spec.ts`).

## Screenshots

The capture script runs the built app in a nested X display, so no window takes focus. Build first (`pnpm build`), then:

```bash
node scripts/capture.mjs --out shot.png --link quest3hud://open/notes   # [--seed-light] [--size 1200x780] [--delay 2500]
node scripts/capture.mjs --stop                                         # shut the display down
```

`--eval <js>` runs in the page before the shot, `--keys a,b` presses keys, `--profile <dir>` or `--empty` pick the data. Seed data lives in `scripts/lib/seed.mjs`; the service's data goes inside the capture profile (`HUD_HOME`). Xephyr is used when installed, else Xvfb (`HUD_CAPTURE_XVFB=1` forces it). Menu accelerators cannot be triggered by synthetic keys. Look at the PNG.

## Not yet checked by a person

Tray icon and menu, close to tray, real file dialogs, deep links on an installed `.deb`, the frameless window on a real window manager, Ctrl shortcuts from the hidden menu, and the Windows and macOS builds. Electron fuses are not set.
