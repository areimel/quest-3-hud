import { app, dialog, protocol } from "electron";
import { brand } from "../shared/brand";
import { startAppearanceBridge } from "./appearanceBridge";
import { setupDevCapture } from "./devCapture";
import { devServerUrl } from "./devServer";
import { deliverDeepLink, markRendererGone, registerDeepLinks } from "./features/deepLink";
import { argvLink } from "./features/deepLinkParse";
import { log } from "./features/logger";
import { APP_SCHEME_ENTRY, applyDevCsp, registerAppProtocol } from "./features/appProtocol";
import { createTray, hasTray } from "./features/tray";
import { registerIpc } from "./ipc/index";
import { buildMenu } from "./menu";
import { createRelaunch } from "./relaunch";
import { findPicture, onServiceReady, service } from "./service/companion";
import { applySettingsToNative, getSettings, onSettingsChanged, updateSettings } from "./store/settings";
import { createWindow, getWindow, handleBeforeQuit, lockDownContents, lockDownSession, setWindowOpener, showWindow } from "./window";

let serviceClosed = false;
let shuttingDown = false;
const relaunch = createRelaunch();

/** Last of all, once the windows are gone (will-quit) or on a signal: a page still open could save into it. */
async function closeService(): Promise<void> {
  try { await service.close(); } catch (e) { log.error("main", "Could not close the companion service", e); }
  serviceClosed = true;
}

/** Closes the service, then ends the process, starting it again if it was launched meanwhile. */
function closeAndExit(): void {
  shuttingDown = true;
  void closeService().then(() => {
    const again = relaunch.options(app.isPackaged);
    if (again) app.relaunch(again);
    app.exit(0);
  });
}

function openMainWindow(): void {
  createWindow({ canHideToTray: hasTray, onRendererGone: markRendererGone });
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
    if (shuttingDown) { relaunch.remember(argv); return; }   // too late for this process
    showWindow();
    const link = argvLink(argv);
    if (link) deliverDeepLink(link);
  });
  app.on("web-contents-created", (_e, contents) => lockDownContents(contents));
  app.on("activate", () => showWindow());                                           // macOS dock click
  app.on("before-quit", () => { shuttingDown = true; handleBeforeQuit(); });
  app.on("will-quit", (e) => {
    if (serviceClosed) return;
    e.preventDefault();
    // Not app.quit() again: the service can close before Electron has finished with this quit, and a quit asked for
    // then is silently dropped, leaving the process running with no window. The windows are already gone here.
    closeAndExit();
  });
  // The app stays alive without a window on macOS only. With close-to-tray the window is hidden, not closed.
  app.on("window-all-closed", () => { if (process.platform !== "darwin") app.quit(); });
  for (const sig of ["SIGINT", "SIGTERM"] as const) {
    process.on(sig, closeAndExit);
  }
  registerDeepLinks(deliverDeepLink);

  void app.whenReady().then(() => {
    log.info("main", `Starting ${brand.name} ${app.getVersion()} (${process.platform}, electron ${process.versions.electron})`);
    lockDownSession();
    const dev = devServerUrl(app.isPackaged);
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
    startAppearanceBridge({
      service,
      onServiceReady: (listener) => { onServiceReady(listener); },
      getMode: () => getSettings().mode,
      setMode: (mode) => { updateSettings({ mode }); },
      onModeChanged: (listener) => { onSettingsChanged((s) => listener(s.mode)); },
      warn: (message, e) => log.warn("appearance", message, e),
    });
    openMainWindow();
    const win = getWindow();
    if (win) setupDevCapture(win);
    createTray();
    buildMenu();
  });
}
