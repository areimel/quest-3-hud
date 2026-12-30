import { app, dialog, protocol } from "electron";
import { brand } from "../shared/brand";
import { setupDevCapture } from "./devCapture";
import { deliverDeepLink, markRendererGone, registerDeepLinks } from "./features/deepLink";
import { argvLink } from "./features/deepLinkParse";
import { log } from "./features/logger";
import { APP_SCHEME_ENTRY, applyDevCsp, registerAppProtocol } from "./features/appProtocol";
import { createTray, hasTray } from "./features/tray";
import { registerIpc } from "./ipc/index";
import { buildMenu } from "./menu";
import { findPicture, service } from "./service/companion";
import { applySettingsToNative } from "./store/settings";
import { createWindow, getWindow, handleBeforeQuit, lockDownContents, lockDownSession, setWindowOpener, showWindow } from "./window";

let serviceClosed = false;

/** Last of all, once the windows are gone (will-quit) or on a signal: a page still open could save into it. */
async function closeService(): Promise<void> {
  try { await service.close(); } catch (e) { log.error("main", "Could not close the companion service", e); }
  serviceClosed = true;
}

function openMainWindow(): void {
  createWindow({ canHideToTray: hasTray, onClosed: markRendererGone });
}
setWindowOpener(openMainWindow);

if (process.platform === "win32") app.setAppUserModelId(brand.appId);
protocol.registerSchemesAsPrivileged([APP_SCHEME_ENTRY]); // privileged schemes: once, before ready

process.on("uncaughtException", (e) => log.error("main", "Uncaught exception", e));
process.on("unhandledRejection", (e) => log.error("main", "Unhandled rejection", e));

if (!app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on("second-instance", (_e, argv) => {
    showWindow();
    const link = argvLink(argv);
    if (link) deliverDeepLink(link);
  });
  app.on("web-contents-created", (_e, contents) => lockDownContents(contents));
  app.on("activate", () => { if (!getWindow()) openMainWindow(); });                // macOS dock click
  app.on("before-quit", handleBeforeQuit);
  app.on("will-quit", (e) => {
    if (serviceClosed) return;
    e.preventDefault();
    // Not app.quit() again: the service can close before Electron has finished with this quit, and a quit asked for
    // then is silently dropped, leaving the process running with no window. The windows are already gone here.
    void closeService().then(() => app.exit(0));
  });
  // The app stays alive without a window on macOS only. With close-to-tray the window is hidden, not closed.
  app.on("window-all-closed", () => { if (process.platform !== "darwin") app.quit(); });
  for (const sig of ["SIGINT", "SIGTERM"] as const) {
    process.on(sig, () => { void closeService().then(() => app.exit(0)); });
  }
  registerDeepLinks(deliverDeepLink);

  void app.whenReady().then(() => {
    log.info("main", `Starting ${brand.name} ${app.getVersion()} (${process.platform}, electron ${process.versions.electron})`);
    lockDownSession();
    const dev = process.env.VITE_DEV_SERVER_URL;
    if (dev) applyDevCsp(dev);
    registerAppProtocol(findPicture);
    try {
      registerIpc();
      applySettingsToNative();   // reads the app's own settings
    } catch (e) {
      // The app's own files cannot be used at all: say so and stop.
      log.error("main", "Could not open the app data", e);
      dialog.showErrorBox(`${brand.name} could not open its data`, e instanceof Error ? e.message : String(e));
      app.exit(1);
      return;
    }
    void service.start();   // the window does not wait; a failure shows in the page with Retry
    openMainWindow();
    const win = getWindow();
    if (win) setupDevCapture(win);
    createTray();
    buildMenu();
  });
}
