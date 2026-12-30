import { BrowserWindow, app, dialog, nativeTheme, screen, session } from "electron";
import { join } from "node:path";
import { brand } from "../shared/brand";
import { WINDOW_BG, resolveMode } from "../shared/settings";
import { appUrl } from "./features/appProtocol";
import type { WindowFrameState } from "../shared/ipc/app";
import { devServerUrl } from "./devServer";
import { emit } from "./ipc/handle";
import { log } from "./features/logger";
import { createRendererRecovery } from "./rendererRecovery";
import { getSettings, onSettingsChanged } from "./store/settings";
import { fitToDisplays, loadWindowState, trackWindowState, type WindowState } from "./store/windowState";

const MIN = { width: 860, height: 560 };
const DEFAULT_SIZE = { width: 1200, height: 780 };

let win: BrowserWindow | null = null;
let quitting = false;                 // the app is going down; let close through
let opener: (() => void) | null = null;   // set by main.ts: opens the main window again after it was closed
const recovery = createRendererRecovery();

export interface WindowOptions {
  canHideToTray: () => boolean;
  /** The page is gone (window closed or its process died); the next one announces itself again. */
  onRendererGone?: () => void;
}

export function getWindow(): BrowserWindow | null {
  return win && !win.isDestroyed() ? win : null;
}

export function windowFrameState(): WindowFrameState {
  const w = getWindow();
  if (!w) return { maximized: false, fullscreen: false, focused: false };
  return { maximized: w.isMaximized(), fullscreen: w.isFullScreen(), focused: w.isFocused() };
}

/** How showWindow() opens a new window (window.ts does not import main). */
export function setWindowOpener(open: () => void): void {
  opener = open;
}

/** Brings the window back from hidden, minimised or behind others; opens it again when it was closed (macOS). */
export function showWindow(): void {
  const w = getWindow();
  // A new window shows itself on ready-to-show. Before app ready (a link in the launch argv) startup opens it.
  if (!w) { if (!quitting && app.isReady()) opener?.(); return; }
  if (w.isMinimized()) w.restore();
  if (!w.isVisible()) w.show();
  w.focus();
}

/** HUD_WINDOW_BOUNDS=1280x800 or x,y,w,h: dev aid that overrides saved bounds (ignored when packaged). */
function boundsOverride(): WindowState["bounds"] | undefined {
  const raw = process.env[`${brand.envPrefix}_WINDOW_BOUNDS`];
  if (!raw || app.isPackaged) return undefined;
  const n = raw.split(/[x,]/).map(Number);
  if (n.some((x) => !Number.isFinite(x))) return undefined;
  if (n.length === 2) return { x: Number.NaN, y: Number.NaN, width: n[0], height: n[1] };
  return n.length === 4 ? { x: n[0], y: n[1], width: n[2], height: n[3] } : undefined;
}

const currentMode = () => resolveMode(getSettings().mode, nativeTheme.shouldUseDarkColors);

/**
 * Keeps the window's ground colour in step with the mode (settings and the OS) so resizes and reloads never flash
 * the wrong one. Stops when the window closes.
 */
function followTheme(w: BrowserWindow): void {
  const paint = (): void => { if (!w.isDestroyed()) w.setBackgroundColor(WINDOW_BG[currentMode()]); };
  const offSettings = onSettingsChanged((s) => { nativeTheme.themeSource = s.mode; paint(); });
  nativeTheme.on("updated", paint);
  w.once("closed", () => { offSettings(); nativeTheme.removeListener("updated", paint); });
}

function loadPage(w: BrowserWindow): void {
  // The built renderer is served from the app scheme (registerAppProtocol), never from file://.
  void w.loadURL(devServerUrl(app.isPackaged) ?? appUrl());
}

/** The window is frameless and the page draws its controls, so a dead page must be replaced. */
function recoverRenderer(w: BrowserWindow, reason: string, opts: WindowOptions): void {
  if (quitting || w.isDestroyed()) return;
  const action = recovery.next(reason, Date.now());
  if (action === "ignore") return;
  opts.onRendererGone?.();
  if (action === "reload") {
    loadPage(w);
  } else if (action === "recreate") {
    replaceWindow(w, opts);
  } else {
    void dialog.showMessageBox({
      type: "error", buttons: ["Try again", "Quit"], defaultId: 0, cancelId: 1,
      message: `${brand.name} keeps crashing`,
      detail: `The window's process stopped repeatedly (${reason}). The log has the details.`,
    }).then(({ response }) => {
      if (response === 1) { app.quit(); return; }
      recovery.reset();
      if (!w.isDestroyed()) replaceWindow(w, opts);
    });
  }
}

/** The new window first: destroying the only one would quit the app. */
function replaceWindow(old: BrowserWindow, opts: WindowOptions): void {
  createWindow(opts, !old.isVisible());
  old.destroy();
}

/** `hidden`: the window it replaces was in the tray, so this one stays there. */
export function createWindow(opts: WindowOptions, hidden = false): BrowserWindow {
  nativeTheme.themeSource = getSettings().mode;

  const override = boundsOverride();
  const state = fitToDisplays(loadWindowState(), screen.getAllDisplays().map((d) => d.workArea));
  const b = override ?? state.bounds;
  const placed = b && Number.isFinite(b.x) && Number.isFinite(b.y);

  const w = new BrowserWindow({
    ...(b ? { width: b.width, height: b.height } : DEFAULT_SIZE),
    ...(placed ? { x: b.x, y: b.y } : {}),
    minWidth: MIN.width, minHeight: MIN.height,
    title: brand.name,
    // The page draws its own title bar: no OS frame off Mac; on Mac the traffic lights stay, inset into the page.
    ...(process.platform === "darwin"
      ? { titleBarStyle: "hidden" as const, trafficLightPosition: { x: 14, y: 12 } }
      : { frame: false }),
    show: false,                                   // shown on ready-to-show: no white flash
    backgroundColor: WINDOW_BG[currentMode()],
    webPreferences: {
      preload: join(__dirname, "preload.js"),
      contextIsolation: true, nodeIntegration: false, sandbox: true,
      additionalArguments: [`--app-mode=${currentMode()}`],
    },
  });
  win = w;
  // Hidden, not removed: the menu's accelerators keep working. Never removeMenu().
  if (process.platform !== "darwin") w.setMenuBarVisibility(false);
  for (const ev of ["maximize", "unmaximize", "enter-full-screen", "leave-full-screen", "focus", "blur"] as const) {
    w.on(ev as "focus", () => emit("window:state-changed", windowFrameState()));
  }
  if (state.maximized && !override) w.maximize();
  if (!override) trackWindowState(w);

  w.once("ready-to-show", () => { if (!hidden) w.show(); });
  w.webContents.once("did-fail-load", (_e, code, desc) => { log.error("window", `Renderer failed to load: ${desc} (${code})`); w.show(); });
  w.webContents.on("render-process-gone", (_e, d) => {
    log.error("window", `Renderer process gone: ${d.reason}`);
    setImmediate(() => recoverRenderer(w, d.reason, opts));   // not from inside the event
  });

  followTheme(w);

  w.on("close", (e) => {
    if (quitting) return;
    if (getSettings().closeToTray && opts.canHideToTray()) { e.preventDefault(); w.hide(); }
  });
  w.on("closed", () => {
    if (win === w) win = null;
    if (!win) opts.onRendererGone?.();   // not when a replacement is already open
  });

  loadPage(w);
  return w;
}

/** Call from app "before-quit": from here on a close really closes (close-to-tray does not hold it). */
export function handleBeforeQuit(): void {
  quitting = true;
}

export function toggleFullscreen(): void {
  const w = getWindow();
  if (w) w.setFullScreen(!w.isFullScreen());
}

/** Session-wide lockdown, once, before any window: only fullscreen is granted; camera, mic and the rest stay denied. */
export function lockDownSession(): void {
  const ses = session.defaultSession;
  ses.setPermissionRequestHandler((_wc, perm, cb) => cb(perm === "fullscreen"));
  ses.setPermissionCheckHandler((_wc, perm) => perm === "fullscreen");
}

/** Per web contents: no navigation away from the app, no new windows, no webviews. */
export function lockDownContents(contents: Electron.WebContents): void {
  contents.setWindowOpenHandler(() => ({ action: "deny" }));
  contents.on("will-navigate", (e) => e.preventDefault());
  contents.on("will-redirect", (e) => e.preventDefault());
  contents.on("will-attach-webview", (e) => e.preventDefault());
}
