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
pnpm dist         # build + .deb in release/  (dist:win, dist:mac: configured, never run)
node scripts/capture.mjs --out shot.png     # screenshot, see "Screenshots"
node scripts/make-icons.mjs                 # regenerate icons (ImageMagick `convert`)
```

Before a commit: `pnpm typecheck && pnpm test`, and check the exit status itself (piping through `tail` or `grep` hides a failure).

## Layout

```
electron/     main.ts window.ts menu.ts menuTemplate.ts windowActions.ts preload.ts devCapture.ts
  ipc/        handle.ts (handle, emit), validate.ts (v.*), app data settings, index.ts (registerIpc)
  store/      settings, window state, export/import (bundle, dataTransfer), the StoreBackend seam
              (backends/json.ts, backends/sqlite.ts), generic collections, sql/ (pure SQLite helpers), migrations/
  features/   appProtocol + appServe (serve the page), deepLink, files (dialogs), tray, notifications, logger, links
shared/       imported by both sides; never imports electron or React
  brand.ts    name, ids, scheme, env prefix, links: the one rebrand file
  ipc/        define.ts, one channel file per part, index.ts (IPC map and types), bridge.ts (window.app)
  commands.ts menuModel.ts settings.ts csp.ts collections/
renderer/     main.tsx, shell/ (AppShell, TitleBar, WindowControls, AppSidebar, CommandPalette, ErrorBoundary,
              useShell, shellModel), screens/<name>/ and screens/registry.ts, components/ (Screen, EmptyState,
              StatusPill, VisorMark, ui/ = shadcn), hooks/, lib/, styles/theme.css
tests/  e2e/  scripts/  build/ (icons)
```

## Adding a screen

1. `renderer/screens/<name>/<Name>Screen.tsx`, default export, wrapped in `<Screen title description actions>`.
2. One line in `SCREENS` in `renderer/screens/registry.ts` (plus its lucide icon import).

```tsx
{ id: "maps", label: "Maps", icon: Map, component: lazy(() => import("./maps/MapsScreen")) },
```

The sidebar, router, command palette, Go menu (Ctrl+1..9 by order) and deep links (`quest3hud://open/<id>[/<itemId>]`) read that list. A screen receives `ScreenProps` (`itemId`, `navigate(screen, itemId?)`). The first entry is the start screen; `placement: "footer"` puts it under the status pill.

- **Toasts:** `import { toast } from "sonner"`. **Confirmations:** shadcn `AlertDialog`.
- **Headset status:** `useLinkStatus()` (`hooks/useLinkStatus.ts`) is a stub returning `{ state: "unpaired" }`; replace its body when the link service exists.
- **Settings:** `useSetting(key)`. A new key goes in `shared/settings.ts` (type, default, heal).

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

## Stored data

In Electron's `userData`: `settings.json` `{version, values}`, `window-state.json`, `logs/main.log`. Reads go through `heal()`; a damaged file is moved aside, a newer-version file is never overwritten. `STORE_BACKEND` in `electron/store/config.ts` picks JSON files (default) or SQLite (`node:sqlite`). The template's collection store and SQL helpers are kept but declare no collections (`shared/collections`, `store/sql/tables`); tests exercise them with `tests/support/collections.ts`. They are candidates to move into `packages/core`.

## Screenshots

The capture script runs the built app in a nested X display, so no window takes focus. Build first (`pnpm build`), then:

```bash
node scripts/capture.mjs --out shot.png --link quest3hud://open/notes   # [--seed-light] [--size 1200x780] [--delay 2500]
node scripts/capture.mjs --stop                                         # shut the display down
```

`--eval <js>` runs in the page before the shot, `--keys a,b` presses keys, `--profile <dir>` or `--empty` pick the data. Seed data lives in `scripts/lib/seed.mjs`. Xephyr is used when installed, else Xvfb (`HUD_CAPTURE_XVFB=1` forces it). Menu accelerators cannot be triggered by synthetic keys. Look at the PNG.

## Not yet checked by a person

Tray icon and menu, close to tray, real file dialogs, deep links on an installed `.deb`, the frameless window on a real window manager, Ctrl shortcuts from the hidden menu, and the Windows and macOS builds. Electron fuses are not set.
